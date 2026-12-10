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

    public struct PedestrianState
    {
        public string Id; public bool Active; public Vec2 Pos; public double Heading;
    }

    public sealed class Simulation
    {
        public const double Dt = 0.02;       // 50 Hz, fixed
        public const int SimVersion = 1;
        public const double CollisionDist = 2.5, NearMissDist = 6.0;
        /// <summary>Fault id for hitting a pedestrian.</summary>
        public const string HitPedestrian = "hit_pedestrian";
        public const double StopSpeed = 0.05;   // m/s: a complete stop, not a roll
        /// <summary>keep_right: how far left of the centreline the middle of the car may be before it counts.</summary>
        public const double KeepRightSlackM = 0.5;

        public readonly Track Track; public readonly uint Seed;
        public readonly VehicleParams Params = new VehicleParams();
        public readonly InputRecorder Recorder = new InputRecorder();
        public readonly List<Fault> Faults = new List<Fault>();
        public VehicleState Ego;
        public NpcState[] Npcs;
        public PedestrianState[] Pedestrians;
        /// <summary>What each of Track.Signals shows right now.</summary>
        public SignalLight[] Lights;
        /// <summary>Braking a careful driver can count on when a signal turns yellow, and the time to react.</summary>
        public const double SignalStopDecel = 3.5, SignalReactionS = 0.7;
        public int Tick;
        public bool Finished, TimedOut;
        /// <summary>End the run on entering the track's end zone. A lesson turns this off and ends the run itself.</summary>
        public bool StopAtEndZone = true;

        // metrics for scoring
        public double SumPosAccelSq, SumJerkSq; public int HarshBrakes, SteerReversals, Collisions, NearMisses;

        // CouldStop is only set when a yellow onset was seen; an unseen onset gets the benefit of the doubt.
        class RuleState { public bool InZone, Faulted, Stopped, CouldStop; public double Over; public double LastFault = -1e9; public SignalLight Light = SignalLight.Red; }
        readonly RuleState[] rs; readonly bool[] contact, nearMiss, hardBraking = new bool[1]; bool[] pedContact;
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
            Pedestrians = new PedestrianState[track.Pedestrians.Count]; pedContact = new bool[Pedestrians.Length];
            Lights = new SignalLight[track.Signals.Count]; UpdateSignals();
            UpdatePedestrians(); UpdateNpcs();   // careful NPCs look at lights and people, so those come first
        }

        double[] npcS, npcV;   // careful NPCs carry state; fixed ones are recomputed from time
        int[] npcGoing;        // a signal a careful NPC decided to drive through on yellow: it keeps going when it turns red

        void UpdateNpcs()
        {
            if (npcS == null) { npcS = new double[Npcs.Length]; npcV = new double[Npcs.Length]; for (int i = 0; i < Npcs.Length; i++) { npcS[i] = Track.Npcs[i].S0; npcV[i] = Track.Npcs[i].Careful ? 0 : Track.Npcs[i].SpeedKmh / 3.6; } npcGoing = new int[Npcs.Length]; for (int i = 0; i < Npcs.Length; i++) npcGoing[i] = -1; }   // careful NPCs pull away from standstill
            for (int i = 0; i < Npcs.Length; i++)
            {
                var n = Track.Npcs[i]; var lane = Track.Lanes[n.Lane];
                if (n.Careful) { UpdateCareful(i, n, lane); continue; }
                double t = Time, v = n.SpeedKmh / 3.6;
                bool active = t >= n.SpawnT;
                double s = n.S0 + v * Math.Max(0, t - n.SpawnT);
                if (!lane.IsRing && s > lane.Length) active = false;                 // left the map
                Npcs[i] = new NpcState { Id = n.Id, Active = active, S = s, Speed = v, Pos = lane.PointAt(s) };
            }
        }

        /// <summary>The careful driver's ceiling on speed for what is ahead on its own lane.</summary>
        const double NpcCarLength = 4.5, NpcAccel = 2.0, NpcBrake = 4.0, NpcComfortBrake = 2.5;

        void UpdateCareful(int i, NpcSpec n, Lane lane)
        {
            bool active = Time >= n.SpawnT;
            double s = npcS[i], v = npcV[i];
            if (!active) { Npcs[i] = new NpcState { Id = n.Id, Active = false, S = s, Speed = v, Pos = lane.PointAt(s) }; return; }
            double front = s + NpcCarLength * 0.8, limit = n.SpeedKmh / 3.6;
            Func<double, double> stopBy = gap => Math.Sqrt(2 * NpcComfortBrake * Math.Max(0, gap));

            // Signals whose stop line lies across this lane, ahead: stop on red and red+yellow, and on yellow
            // unless already too close to stop - the same judgement the learner is held to.
            for (int k = 0; k < Track.Signals.Count; k++)
            {
                var sg = Track.Signals[k];
                Vec2 mid = (sg.LineA + sg.LineB) * 0.5;
                double sl = lane.ProjectS(mid);
                // The line has to lie across this lane, not just near it: on a two-way street the oncoming
                // direction's stop line is 3.5 m away and belongs to someone else.
                if (SegmentDistance(lane.PointAt(sl), sg.LineA, sg.LineB) > 1.0) continue;
                if (sl < front - 0.5) { if (npcGoing[i] == k) npcGoing[i] = -1; continue; }
                double gap = sl - front - 0.8;
                SignalLight l = Lights[k];
                if (l == SignalLight.Green) continue;
                // Too close to stop when it turned yellow: drive on, and do not then brake in the junction at red.
                if (npcGoing[i] == k) continue;
                if (l == SignalLight.Yellow && gap < v * SignalReactionS + v * v / (2 * SignalStopDecel)) { npcGoing[i] = k; continue; }
                limit = Math.Min(limit, stopBy(gap));
            }
            // Crossings: wait while anyone is on the crossing or at its kerb edge.
            foreach (var r in Track.Rules)
            {
                if (r.Type != "must_yield_pedestrian") continue;
                var z = Track.Zones[r.Zone]; var walk = Track.Zones[r.WalkZone];
                double sz = lane.ProjectS(z.Mid);
                if (Vec2.Distance(lane.PointAt(sz), z.Mid) > 4 || sz < front - 3) continue;
                bool someone = false;
                for (int k = 0; k < Pedestrians.Length; k++) if (Pedestrians[k].Active && walk.Contains(Pedestrians[k].Pos)) { someone = true; break; }
                if (someone) limit = Math.Min(limit, stopBy(sz - 3 - front));
            }
            // The car in front - another NPC on this lane, or the learner if they are on it - with a 2 s gap.
            double lead = double.MaxValue;
            for (int k = 0; k < Npcs.Length; k++)
            {
                if (k == i || !Npcs[k].Active || Track.Npcs[k].Lane != n.Lane) continue;
                double ds = Npcs[k].S - s; if (lane.IsRing && ds < 0) ds += lane.Length;
                if (ds > 0) lead = Math.Min(lead, ds);
            }
            double se = lane.ProjectS(Ego.Pos);
            if (Vec2.Distance(lane.PointAt(se), Ego.Pos) < 2.5 && se > s) lead = Math.Min(lead, se - s);
            if (lead < double.MaxValue)
            {
                double gap = lead - NpcCarLength - 2.0;
                limit = Math.Min(limit, Math.Min(stopBy(gap), gap / 2.0 + 1.0));
            }

            double target = Math.Max(0, limit);
            if (v < target) v = Math.Min(target, v + NpcAccel * Dt); else v = Math.Max(target, v - NpcBrake * Dt);
            s += v * Dt;
            if (lane.IsRing) s %= lane.Length;
            bool gone = !lane.IsRing && s > lane.Length;
            npcS[i] = s; npcV[i] = v;
            Npcs[i] = new NpcState { Id = n.Id, Active = !gone, S = s, Speed = v, Pos = lane.PointAt(Math.Min(s, lane.Length)) };
        }

        /// <summary>Where a pedestrian is at time t: walking A->B, waiting, walking B->A, waiting, ... from spawn_t.
        /// Public and pure so a driver (or a test) can look ahead, as a real driver watches the kerb.</summary>
        public static PedestrianState PedestrianAt(PedestrianSpec p, double t)
        {
            var st = new PedestrianState { Id = p.Id };
            double since = t - p.SpawnT;
            if (since < 0) { st.Pos = p.A; return st; }
            int cycle = (int)Math.Floor(since / p.PeriodS);
            double phase = since - cycle * p.PeriodS, walk = p.WalkS;
            bool back = (cycle & 1) == 1;
            Vec2 from = back ? p.B : p.A, to = back ? p.A : p.B;
            Vec2 d = to - from;
            st.Heading = Math.Atan2(d.Y, d.X);
            if (phase < walk) { st.Active = true; st.Pos = from + d * (phase / walk); }
            else st.Pos = to;   // standing at the far kerb until the next walk
            return st;
        }

        static double SegmentDistance(Vec2 p, Vec2 a, Vec2 b)
        {
            Vec2 ab = b - a, ap = p - a; double l2 = ab.X * ab.X + ab.Y * ab.Y;
            double k = l2 <= 0 ? 0 : Math.Max(0, Math.Min(1, (ap.X * ab.X + ap.Y * ab.Y) / l2));
            return Vec2.Distance(p, a + ab * k);
        }

        void UpdateSignals() { for (int i = 0; i < Lights.Length; i++) Lights[i] = Track.Signals[i].At(Time); }

        void UpdatePedestrians()
        {
            for (int i = 0; i < Pedestrians.Length; i++) Pedestrians[i] = PedestrianAt(Track.Pedestrians[i], Time);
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
            UpdateSignals(); UpdatePedestrians(); UpdateNpcs();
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

        /// <summary>Shortest distance from p to the car's centreline, rear bumper to front bumper (the car's origin is
        /// its rear axle, so the body runs from 0.9 m behind it to 3.6 m ahead).</summary>
        public double DistanceToCar(Vec2 p)
        {
            Vec2 h = new Vec2(Math.Cos(Ego.Heading), Math.Sin(Ego.Heading));
            Vec2 a = Ego.Pos - h * 0.9, b = Ego.Pos + h * 3.6, ab = b - a, ap = p - a;
            double t = Math.Max(0, Math.Min(1, (ap.X * ab.X + ap.Y * ab.Y) / (ab.X * ab.X + ab.Y * ab.Y)));
            return Vec2.Distance(p, a + ab * t);
        }

        void CheckContacts()
        {
            for (int i = 0; i < Pedestrians.Length; i++)
            {
                if (!Pedestrians[i].Active) { pedContact[i] = false; continue; }
                double d = DistanceToCar(Pedestrians[i].Pos);
                // Its own fault id, not "collision": hitting a person ends a driving lesson on the spot (LessonRun).
                if (d < 1.1 && !pedContact[i]) { pedContact[i] = true; Collisions++; AddFault(HitPedestrian, null, Severity.Critical); }
                else if (d > 2.0) pedContact[i] = false;
            }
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
                else if (spec.Type == "must_stop_at_signal")
                {
                    // VMF 3 kap. 6 §. Judged as the front bumper crosses into `zone` (the stop line onwards):
                    // red or red+yellow -> the rule's severity; yellow -> YellowSeverity, but only if the car could
                    // have stopped when the light turned (distance to the line vs. reaction + braking at 3.5 m/s²).
                    int si = Track.Signals.FindIndex(x => x.Id == spec.Signal);
                    SignalLight light = Lights[si];
                    var zone = Track.Zones[spec.Zone];
                    Vec2 front = Ego.Pos + new Vec2(Math.Cos(Ego.Heading), Math.Sin(Ego.Heading)) * 3.6;
                    if (light == SignalLight.Yellow && st.Light == SignalLight.Green)
                    {
                        double v = Ego.Speed, need = v * SignalReactionS + v * v / (2 * SignalStopDecel);
                        st.CouldStop = zone.DistanceTo(front) > need;
                    }
                    st.Light = light;
                    bool inZ = zone.Contains(front) || zone.Contains(Ego.Pos);
                    if (inZ && !st.InZone)
                    {
                        if (light == SignalLight.Red || light == SignalLight.RedYellow) AddFault(spec.Id, spec.FactId, spec.Severity);
                        else if (light == SignalLight.Yellow && st.CouldStop) AddFault(spec.Id, spec.FactId, spec.YellowSeverity);
                    }
                    st.InZone = inZ;
                }
                else if (spec.Type == "must_yield_pedestrian")
                {
                    // Entering the crossing while someone is on it or about to step onto it (TrF 3 kap. 61 §).
                    // Judged at the moment the car enters, once per entry: a pedestrian who steps out in front of a
                    // car already on the crossing is not the driver's fault.
                    bool inZ = Track.Zones[spec.Zone].Contains(Ego.Pos) || Track.Zones[spec.Zone].Contains(Ego.Pos + new Vec2(Math.Cos(Ego.Heading), Math.Sin(Ego.Heading)) * 3.6);
                    if (inZ && !st.InZone)
                    {
                        var walk = Track.Zones[spec.WalkZone];
                        for (int i = 0; i < Pedestrians.Length; i++)
                            if (Pedestrians[i].Active && walk.Contains(Pedestrians[i].Pos)) { AddFault(spec.Id, spec.FactId, spec.Severity); break; }
                    }
                    st.InZone = inZ;
                }
                else if (spec.Type == "keep_right")
                {
                    // TrF 3 kap. 7 §. The middle of the car more than half a metre left of the centreline, for a
                    // second, on a road with a middle. Not judged where two carriageways overlap (a junction: the
                    // turn itself) or across the road rather than along it. Back on the right side re-arms it.
                    bool wrong = false, right = false;
                    Vec2 h = new Vec2(Math.Cos(Ego.Heading), Math.Sin(Ego.Heading)), mid = Ego.Pos + h * 1.35;
                    Carriageway on = null; double left = 0; Vec2 tan = h; int count = 0;
                    foreach (var cw in Track.Carriageways)
                    {
                        double l; Vec2 tg;
                        if (cw.Offset(mid, out l, out tg)) { count++; on = cw; left = l; tan = tg; }
                    }
                    if (count == 1 && on.Centre != CentreLine.None)
                    {
                        double along = h.X * tan.X + h.Y * tan.Y;
                        if (Math.Abs(along) > 0.7)
                        {
                            double side = along > 0 ? left : -left;   // positive = left of the middle, the way the car is going
                            wrong = side > KeepRightSlackM; right = side < 0;
                        }
                    }
                    if (wrong) { st.Over += Dt; if (st.Over >= 1.0 && !st.Faulted) { st.Faulted = true; AddFault(spec.Id, spec.FactId, spec.Severity); } }
                    else { st.Over = 0; if (right) st.Faulted = false; }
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
