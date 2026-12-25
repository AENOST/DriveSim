// Deterministic fixed-step simulation of one track run: ego vehicle + scripted road users + rule predicates + metrics.
// A run is a pure function of (track, seed, input stream). No wall clock, no UnityEngine, no hidden randomness.
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    public struct Fault
    {
        public double T; public string RuleId; public string FactId; public Severity Severity;
        /// <summary>What was measured when it happened, so the instructor's explanation can say what the learner did
        /// rather than only which rule (2026-12-14). SpeedKmh: the car's speed at that moment. Measured: one
        /// rule-specific value, NaN when the rule has none - must_yield: seconds before the other car would have
        /// reached the conflict point; must_stop_at_signal: the light, as (int)SignalLight; must_stop: the lowest
        /// speed inside the stop zone, km/h; min_following_time: the time gap to the car in front, s.</summary>
        public double SpeedKmh, Measured;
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
                if (l.Throttle == i.Throttle && l.Brake == i.Brake && l.Steer == i.Steer && l.Reverse == i.Reverse && l.Signal == i.Signal && l.NoSteeringHelp == i.NoSteeringHelp) return;
            }
            Frames.Add(new InputFrame { Tick = tick, Input = i });
        }
    }

    public struct NpcState
    {
        public string Id; public bool Active; public Vec2 Pos; public double Speed; public double S;
        /// <summary>The indicator this car would show: a turn of more than 45° within the next 35 m of its lane.</summary>
        public Indicator Turn;
        /// <summary>Knocked off its way by a crash (Crash.cs), or on the way back to it: draw it at Pos, pointing Heading.</summary>
        public bool Loose; public double Heading;
    }

    public struct PedestrianState
    {
        public string Id; public bool Active; public Vec2 Pos; public double Heading;
        /// <summary>Walking round a block (PedestrianSpec.Loop): never on the road, never about to cross. Active stays
        /// false, because to every crossing rule Active means "using the crossing".</summary>
        public bool OnPavement;
    }

    public sealed partial class Simulation
    {
        public const double Dt = 0.02;       // 50 Hz, fixed
        public const int SimVersion = 1;
        public const double CollisionDist = 2.5, NearMissDist = 6.0;
        /// <summary>Fault id for hitting a pedestrian.</summary>
        public const string HitPedestrian = "hit_pedestrian";
        public const double StopSpeed = 0.05;   // m/s: a complete stop, not a roll
        /// <summary>keep_right: how far left of the centreline the middle of the car may be before it counts.</summary>
        public const double KeepRightSlackM = 0.5;
        /// <summary>keep_right is not judged this close to another street: where a turn finishes.</summary>
        public const double KeepRightJunctionGraceM = 8.0;

        public readonly Track Track; public readonly uint Seed;
        public readonly VehicleParams Params = new VehicleParams();
        public readonly InputRecorder Recorder = new InputRecorder();
        public readonly List<Fault> Faults = new List<Fault>();

        /// <summary>What this drive actually put the learner to the test on, by rule type (2026-12-14), so a lesson
        /// summary only calls something a strength when it happened: Tested counts situations that really tested the
        /// rule (a junction with traffic coming, a zebra with someone there, a signal crossed, a stop line), Seconds
        /// counts time under it (inside a signed limit, following another car, on a road with a middle). Not part of
        /// StateHash: it only watches.</summary>
        public sealed class Exposure { public int Tested; public double Seconds; }
        public readonly Dictionary<string, Exposure> Tested = new Dictionary<string, Exposure>();
        /// <summary>Metres driven, and seconds spent moving (over 1 km/h).</summary>
        public double DistanceM, MovingS;
        Exposure Exp(string type) { Exposure e; if (!Tested.TryGetValue(type, out e)) Tested[type] = e = new Exposure(); return e; }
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
        class RuleState { public bool InZone, Faulted, Stopped, CouldStop; public double Over; public double LastFault = -1e9; public SignalLight Light = SignalLight.Red; public double MinV = double.MaxValue; }
        readonly RuleState[] rs; readonly bool[] contact, nearMiss, hardBraking = new bool[1]; bool[] pedContact;
        uint hash = 0x811c9dc5u; double prevAccel; int lastSteerSign; bool started;

        public double Time { get { return Tick * Dt; } }
        public bool Done { get { return Finished || TimedOut || areaOver; } }
        public string StateHash { get { return hash.ToString("x8"); } }

        public Simulation(Track track, uint seed)
        {
            Track = track; Seed = seed;
            Ego = new VehicleState { Pos = track.EgoPos, Heading = track.EgoHeadingRad, Speed = track.EgoSpeedMps };
            Npcs = new NpcState[track.Npcs.Count];
            spec = track.Npcs.ToArray();   // each NPC's current way; a respawning one may take another (NpcSpec.Alts)
            rs = new RuleState[track.Rules.Count]; for (int i = 0; i < rs.Length; i++) rs[i] = new RuleState();
            contact = new bool[Npcs.Length]; nearMiss = new bool[Npcs.Length];
            Pedestrians = new PedestrianState[track.Pedestrians.Count]; pedContact = new bool[Pedestrians.Length];
            Lights = new SignalLight[track.Signals.Count]; UpdateSignals();
            // Per-run variety, drawn once from the seed in a fixed order, so a run still replays exactly.
            variety = new Rng(seed ^ 0x5bd1e995u);
            pedOffset = new double[track.Pedestrians.Count];
            for (int i = 0; i < pedOffset.Length; i++) if (track.Pedestrians[i].Vary && track.Pedestrians[i].Loop == null) pedOffset[i] = variety.Next() * 2 * track.Pedestrians[i].PeriodS;
            pedSeed = seed * 2654435761u ^ 0x3c6ef372u;   // its own stream: roaming takes no draws from the traffic's
            // Round a block, the offset is a share of a lap in seconds, the same for everybody in a group. Same stream as
            // roaming, so adding people leaves the traffic exactly as it was.
            for (int i = 0; i < pedOffset.Length; i++)
            {
                var p = track.Pedestrians[i]; if (p.Loop == null || !p.Vary) continue;
                uint who = 2166136261u; unchecked { foreach (char ch in p.Group ?? p.Id) who = (who ^ ch) * 16777619u; }
                pedOffset[i] = Draw((int)(who & 0x7fffffff), pedSeed) * LapS(p);
            }
            FindCrossers();
            npcShift = new double[track.Npcs.Count];
            for (int i = 0; i < npcShift.Length; i++) if (track.Npcs[i].VaryS > 0) npcShift[i] = variety.Next() * track.Npcs[i].VaryS;
            // After every other draw, and only for the NPCs that have a place to start: other tracks replay as before.
            npcStart = new double[track.Npcs.Count];
            for (int i = 0; i < npcStart.Length; i++) if (track.Npcs[i].StartS > 0 && variety.Next() < 0.8) npcStart[i] = track.Npcs[i].StartS;
            UpdatePedestrians(); UpdateNpcs();   // careful NPCs look at lights and people, so those come first
        }

        double[] npcTarget;             // the speed each careful NPC last chose (NaN: not chosen yet)
        double[] npcS, npcV, npcPull;   // careful NPCs carry state; fixed ones are recomputed from time
        int[] npcGoing;        // a signal a careful NPC decided to drive through on yellow: it keeps going when it turns red
        int[] npcNextStop; double[] npcDwell;   // careful NPCs with stops (a bus): the next stop, and time left there
        bool[] npcBlocked;     // standing right behind something: it is not about to arrive anywhere
        bool[] npcHeld;        // standing (or nearly) at its own red light: not about to arrive past it either
        // Respawning NPCs (RespawnS > 0): on the road or not, when it last left, and when anything last drove in at
        // each entry point - two cars due at the same street end in the same step must not appear on top of each other.
        bool[] npcIn; double[] npcGoneAt;
        readonly uint pedSeed;
        readonly Rng variety; readonly double[] pedOffset, npcShift, npcStart;   // per-run variety (VaryS, Vary)
        readonly NpcSpec[] spec;

        /// <summary>NPC i as it drives now: Track.Npcs[i], or on one of its alternative ways since it came back.
        /// A view draws its lane from this, not from Track.Npcs.</summary>
        public NpcSpec NpcSpecOf(int i) { return spec[i]; }

        /// <summary>Where pedestrian i is at time t in this run: their timetable, shifted by this run's offset when
        /// they vary. A driver (or a test bot) looking ahead must ask this, not the bare timetable.</summary>
        public PedestrianState PedestrianAt(int i, double t)
        {
            var p = Track.Pedestrians[i];
            if (p.Child != null) return ChildAt(i, t);
            if (p.Loop != null) return OnLoopAt(p, t + pedOffset[i]);
            return p.RoamOn.HasValue ? RoamingAt(p, t + pedOffset[i], pedSeed + (uint)i * 7919u) : PedestrianAt(p, t + pedOffset[i]);
        }

        static double LapS(PedestrianSpec p) { return p.Loop.Length / (p.SpeedKmh / 3.6) + p.PauseS; }

        /// <summary>Someone walking round a block at time t: a pure function of time, like everyone else.</summary>
        static PedestrianState OnLoopAt(PedestrianSpec p, double t)
        {
            double v = p.SpeedKmh / 3.6, lap = LapS(p), s = 0;
            double into = t - Math.Floor(t / lap) * lap, before = p.PauseAtM / v;   // counted from the loop's start
            bool stands = into >= before && into < before + p.PauseS;
            s = stands ? p.PauseAtM : (into < before ? into : into - p.PauseS) * v;
            // The way they face is taken over the metre around them, so nobody snaps round where the way bends.
            double h; s += p.StartM; Vec2 at = p.Loop.At(s, out h), d = p.Loop.At(s + 0.5, out h) - p.Loop.At(s - 0.5, out h);
            h = Math.Atan2(d.Y, d.X);
            return new PedestrianState { Id = p.Id, OnPavement = true, Heading = h, Pos = at + new Vec2(-Math.Sin(h), Math.Cos(h)) * p.SideM };
        }

        // People who never leave the pavement are only followed near the learner: a town has a thousand of them, and
        // nothing further off can touch the car or be seen. Which loops are near is looked up twice a second.
        const double LoopNearM = 260.0;
        const int LoopEvery = 25;
        int[] crossers, loopers; bool[] crosses; readonly List<int> nearby = new List<int>();
        void FindCrossers()
        {
            var c = new List<int>(); var l = new List<int>();
            for (int i = 0; i < Track.Pedestrians.Count; i++) (Track.Pedestrians[i].Loop == null ? c : l).Add(i);
            crossers = c.ToArray(); loopers = l.ToArray();
            foreach (int i in loopers) Pedestrians[i] = PedestrianAt(i, 0);
            crosses = new bool[Track.Pedestrians.Count];
            foreach (int i in crossers) crosses[i] = GoesOverRoad(Track.Pedestrians[i]);
        }
        /// <summary>Does their walk take them over a road, rather than along the pavement? Yes where no roads are described.</summary>
        bool GoesOverRoad(PedestrianSpec p)
        {
            if (Track.Carriageways.Count == 0) return true;
            for (double u = 0; u <= 1.001; u += 0.05)
                foreach (var c in Track.Carriageways) { double left; Vec2 tan; if (c.Offset(p.A + (p.B - p.A) * u, out left, out tan)) return true; }
            return false;
        }
        /// <summary>The people round the blocks near the learner now, as indices in Pedestrians. The others stand where they
        /// were last seen, further than LoopNearM away: a view should skip them.</summary>
        public IList<int> NearbyWalkers { get { return nearby; } }
        /// <summary>Everybody else: people who use a crossing or walk a stretch to and fro. Always up to date.</summary>
        public IList<int> OtherPeople { get { return crossers; } }

        /// <summary>A person with a will of their own (PedestrianSpec.RoamOn): as PedestrianAt, but every wait has its own
        /// way and distance along the pavement, and every other round there-and-back may be left out - then they stay on
        /// their side and walk on. Pure in (p, t, seed), so looking ahead still shows what will happen.</summary>
        static PedestrianState RoamingAt(PedestrianSpec p, double t, uint seed)
        {
            double since = t - p.SpawnT, round = 2 * p.PeriodS;
            if (since < 0) return PedestrianAt(p, t);
            int m = (int)Math.Floor(since / round);
            double inRound = since - m * round, walk = p.WalkS;
            bool skip = StaysIn(m, seed);
            Vec2 ab = p.B - p.A;
            if (!skip && (inRound < walk || (inRound >= p.PeriodS && inRound < p.PeriodS + walk))) return PedestrianAt(p, t);   // crossing
            if (!skip && inRound < p.PeriodS)   // waiting at B, to come back
                return Waiting(p, p.B, RoamTo(p, p.B, m * 2, p.PeriodS - walk, seed), ab * -1, inRound - walk, p.PeriodS - inRound);
            // Waiting at A: from the last return to the next crossing, straight through a round it leaves out.
            int from = skip ? m - 1 : m, next = m + 1;
            if (!skip && StaysIn(next, seed)) next++;
            double arrived = from * round + p.PeriodS + walk, leaves = next * round;
            return Waiting(p, p.A, RoamTo(p, p.A, from * 2 + 1, leaves - arrived, seed), ab, since - arrived, leaves - since);
        }

        static double Draw(int n, uint seed) { unchecked { return new Rng(seed ^ ((uint)n * 0x9e3779b9u)).Next(); } }
        /// <summary>Half of the odd rounds: never the first, never two in a row.</summary>
        static bool StaysIn(int round, uint seed) { return (round & 1) == 1 && Draw(round, seed ^ 0x51edu) < 0.5; }
        static Vec2? RoamTo(PedestrianSpec p, Vec2 kerb, int wait, double seconds, uint seed)
        {
            Vec2 back = p.RoamBack.Value, on = p.RoamOn.Value;
            bool turn = Draw(wait, seed ^ 0xa11u) < 0.5;
            Vec2 way = turn ? back : on; if (way.Length < 4) way = turn ? on : back;
            // No further than there and back in the time, less a moment to stand; 40-100 % of that.
            double most = Math.Min(way.Length, Math.Max(0, seconds - PedestrianSpec.KerbS) * 0.5 * p.SpeedKmh / 3.6);
            if (most < 0.5) return null;
            return kerb + way * (most / way.Length * (0.4 + 0.6 * Draw(wait, seed ^ 0xd157u)));
        }
        readonly Dictionary<long, double> entryUsed = new Dictionary<long, double>();
        const double EntryClearM = 14.0, EntryEgoClearM = 25.0, EntrySpacingS = 3.0;

        // Where the fixed things lie along each careful NPC's own lane: signal stop lines, bumps, zebras, its yield
        // points and bus stops. They never move, so they are measured once per lane (or per NPC) instead of every
        // step - in a big town that projection was most of the cost of a step (2026-12-13). Same values, same order,
        // same decisions: only when they are computed changes.
        sealed class LaneCache { public double[] SigS, BumpS, PedS; public bool[] SigOn, BumpOn; public int[] PedRule; public Vec2[] SigDir; }
        readonly Dictionary<string, LaneCache> laneCache = new Dictionary<string, LaneCache>();
        double[][] yieldS, stopS, yieldWaitS; bool[][] yieldOn, stopOn;

        LaneCache CacheFor(string laneId, Lane lane)
        {
            LaneCache c;
            if (laneCache.TryGetValue(laneId, out c)) return c;
            c = new LaneCache();
            int ns = Track.Signals.Count; c.SigS = new double[ns]; c.SigOn = new bool[ns]; c.SigDir = new Vec2[ns];
            for (int k = 0; k < ns; k++)
            {
                var sg = Track.Signals[k]; Vec2 mid = (sg.LineA + sg.LineB) * 0.5;
                c.SigS[k] = lane.ProjectS(mid);
                c.SigOn[k] = SegmentDistance(lane.PointAt(c.SigS[k]), sg.LineA, sg.LineB) <= 1.0;
                c.SigDir[k] = Dir(lane, c.SigS[k]);
            }
            int nb = Track.Bumps.Count; c.BumpS = new double[nb]; c.BumpOn = new bool[nb];
            for (int k = 0; k < nb; k++)
            {
                var b = Track.Bumps[k];
                c.BumpS[k] = lane.ProjectS(b.At);
                c.BumpOn[k] = Vec2.Distance(lane.PointAt(c.BumpS[k]), b.At) <= b.Width / 2 + 0.5;
            }
            var pr = new List<int>(); var ps = new List<double>();
            for (int k = 0; k < Track.Rules.Count; k++)
            {
                var r = Track.Rules[k];
                if (r.Type != "must_yield_pedestrian") continue;
                var z = Track.Zones[r.Zone];
                double sz = lane.ProjectS(z.Mid);
                if (Vec2.Distance(lane.PointAt(sz), z.Mid) > 4) continue;   // this lane never comes near that zebra
                pr.Add(k); ps.Add(sz);
            }
            c.PedRule = pr.ToArray(); c.PedS = ps.ToArray();
            laneCache[laneId] = c;
            return c;
        }

        // The junction box behind each signal's stop line: the zone the lights govern. Found once.
        Zone[] signalBox;
        Zone SignalBox(int k)
        {
            if (signalBox == null)
            {
                signalBox = new Zone[Track.Signals.Count];
                for (int q = 0; q < signalBox.Length; q++)
                {
                    var sg = Track.Signals[q]; Vec2 mid = (sg.LineA + sg.LineB) * 0.5;
                    double a = (sg.FacingDeg + 180) * Math.PI / 180;   // the face looks at the traffic; it travels the other way
                    Vec2 ahead = mid + new Vec2(Math.Cos(a), Math.Sin(a)) * 7;
                    if (Track.Network != null)
                        foreach (var j in Track.Network.Junctions)
                            if (Track.Zones[j.AtZone].Contains(ahead)) { signalBox[q] = Track.Zones[j.AtZone]; break; }
                }
            }
            return signalBox[k];
        }

        /// <summary>Is someone still in the junction behind this signal, crossing this way (or mid-turn)? A green
        /// light does not mean driving into a car that is clearing the junction - the learner finishing a left turn
        /// as the light changes, say (VMF: grönt ljus ger inte rätt att köra in i korsningen om den inte är fri).</summary>
        bool SignalBoxBusy(int k, int self, Vec2 mine)
        {
            var box = SignalBox(k);
            if (box == null) return false;
            for (int q = 0; q < Npcs.Length; q++)
            {
                if (q == self || !Npcs[q].Active || box.DistanceTo(Npcs[q].Pos) > 8.1) continue;   // no part of it, nor 8 m on, reaches the box
                Vec2 dq = Dir(Track.Lanes[spec[q].Lane], Npcs[q].S);
                // Its nose counts, not only its reference point 3.6 m behind: a car committed on yellow behind a slow
                // turner was already in the crossroads while its middle was not, and the green side drove into it
                // (2026-12-22, Storgatan J1).
                // And one that has decided to drive through on yellow and will be in it within a few metres: the
                // green side waits for it at the line instead of meeting it in the middle and locking up.
                bool coming = npcGoing != null && npcGoing[q] >= 0 && box.Contains(Npcs[q].Pos + dq * 8.0);
                if (!coming && !box.Contains(Npcs[q].Pos) && !box.Contains(Npcs[q].Pos + dq * 3.6)) continue;
                if (Math.Abs(dq.X * mine.X + dq.Y * mine.Y) < 0.7) return true;
            }
            if (box.Contains(Ego.Pos))
            {
                double ex = Math.Cos(Ego.Heading), ey = Math.Sin(Ego.Heading);
                if (Math.Abs(ex * mine.X + ey * mine.Y) < 0.7) return true;
            }
            return false;
        }

        double[][] npcLimit; double[] npcTop; double maxTop; const double LimitStepM = 4.0; const int LimitRun = 32;

        // Other road users by 40 m grid cell, rebuilt each step: every car used to look at every other car several
        // times a step, which in the bigger town (349 cars) cost 150 ms of CPU per simulated second. Candidates are
        // sorted by index, so the answers - and the state hash - are what the full scan gave.
        // The grid is a plain array over the town, each cell a chain through npcNext; whoever is outside it is in the
        // nearest cell at its edge (2026-12-23, 811 cars: the look-ups themselves had become the cost).
        int[] cellHead, npcNext; Vec2[] npcFrom; int gridX, gridY, gridW, gridH;
        readonly List<int> near = new List<int>();
        const double NpcCell = 40.0;
        static long NpcKey(int x, int y) { return ((long)x << 32) ^ (uint)y; }

        int Column(double x) { return Math.Max(0, Math.Min(gridW - 1, (int)Math.Floor(x / NpcCell) - gridX)); }
        int Row(double y) { return Math.Max(0, Math.Min(gridH - 1, (int)Math.Floor(y / NpcCell) - gridY)); }

        void BuildNpcCells()
        {
            if (cellHead == null)
            {
                double x0 = 0, y0 = 0, x1 = 0, y1 = 0;
                foreach (var l in Track.Lanes.Values)
                    if (!l.IsRing) foreach (var p in l.Points) { x0 = Math.Min(x0, p.X); y0 = Math.Min(y0, p.Y); x1 = Math.Max(x1, p.X); y1 = Math.Max(y1, p.Y); }
                gridX = (int)Math.Floor(x0 / NpcCell); gridY = (int)Math.Floor(y0 / NpcCell);
                gridW = Math.Min(400, (int)Math.Floor(x1 / NpcCell) - gridX + 1); gridH = Math.Min(400, (int)Math.Floor(y1 / NpcCell) - gridY + 1);
                cellHead = new int[gridW * gridH]; npcNext = new int[Npcs.Length]; npcFrom = new Vec2[Npcs.Length];
            }
            for (int c = 0; c < cellHead.Length; c++) cellHead[c] = -1;
            for (int k = Npcs.Length - 1; k >= 0; k--)
            {
                // Before its first update a car has no position yet: use where it starts.
                bool known = Npcs[k].Id != null;
                if (known && !Npcs[k].Active) continue;   // off the road: one that drives in this step was not here at its start
                Vec2 at = npcFrom[k] = known ? Npcs[k].Pos : Track.Lanes[spec[k].Lane].PointAt(npcS[k]);
                int cell = Row(at.Y) * gridW + Column(at.X);
                npcNext[k] = cellHead[cell]; cellHead[cell] = k;
            }
        }

        /// <summary>Every NPC that was on the road within r (plus a step's travel) of p at the start of this step, in index order.</summary>
        List<int> Near(Vec2 p, double r)
        {
            near.Clear();
            r += 3.0;   // they move during the step; the exact tests that follow use current positions
            int x0 = Column(p.X - r), x1 = Column(p.X + r), y0 = Row(p.Y - r), y1 = Row(p.Y + r);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    for (int k = cellHead[y * gridW + x]; k >= 0; k = npcNext[k])
                    {
                        double dx = npcFrom[k].X - p.X, dy = npcFrom[k].Y - p.Y;
                        if (dx * dx + dy * dy <= r * r) near.Add(k);
                    }
            near.Sort();
            return near;
        }

        void CacheNpcPoints()
        {
            int nn = Npcs.Length;
            yieldS = new double[nn][]; yieldOn = new bool[nn][]; stopS = new double[nn][]; stopOn = new bool[nn][]; npcLimit = new double[nn][]; yieldWaitS = new double[nn][]; npcTop = new double[nn]; npcLaneIx = new int[nn]; yieldId = new int[nn][];
            for (int i = 0; i < nn; i++) CacheNpc(i);
        }

        /// <summary>NPC i's fixed points along its current way: limits, give-way points, stops. Again on a new way.</summary>
        readonly Dictionary<Lane, double[]> laneLimit = new Dictionary<Lane, double[]>();

        void CacheNpc(int i)
        {
            {
                var n = spec[i]; var lane = Track.Lanes[n.Lane];
                npcTop[i] = n.SpeedKmh / 3.6;
                if (n.FollowLimits)
                {
                    // The signed limit along its way, every LimitStepM, in m/s (2 km/h under it); no sign = SpeedKmh.
                    int cnt = (int)Math.Ceiling(lane.Length / LimitStepM) + 1;
                    npcLimit[i] = new double[cnt];
                    double[] signed;
                    if (!laneLimit.TryGetValue(lane, out signed))
                    {
                        // Looked up once per way and shared by everyone who drives it: a car coming back on another way
                        // used to cost one long step for this.
                        laneLimit[lane] = signed = new double[cnt];
                        List<RuleSpec> rules = null;
                        for (int k = 0; k < cnt; k++)
                        {
                            double kmh, tol;
                            if (k % LimitRun == 0)
                            {
                                // Only the rules round this stretch: asking all of them for every point was most of the time
                                // it took to start the big town (1.7 s in one frame on Kirill's PC, 2026-12-24).
                                Vec2 lo = lane.PointAt(k * LimitStepM), hi = lo;
                                for (int q = k + 1; q < Math.Min(cnt, k + LimitRun); q++)
                                {
                                    Vec2 at = lane.PointAt(q * LimitStepM);
                                    lo = new Vec2(Math.Min(lo.X, at.X), Math.Min(lo.Y, at.Y)); hi = new Vec2(Math.Max(hi.X, at.X), Math.Max(hi.Y, at.Y));
                                }
                                rules = Track.SpeedRulesIn(lo, hi);
                            }
                            signed[k] = Track.SpeedLimitAt(lane.PointAt(k * LimitStepM), rules, out kmh, out tol) ? kmh : double.PositiveInfinity;
                            if (Track.DarkSeenM > 0)   // the others come up to a zebra ready to stop too
                                foreach (var c in Track.Crossings) if (Vec2.Distance(lane.PointAt(k * LimitStepM), (c.A + c.B) * 0.5) < Track.DarkSeenM + c.Width / 2 + 4) { signed[k] = Math.Min(signed[k], Sight.SafeKmh(Track.DarkSeenM)); break; }
                            if (Track.Buses != null) signed[k] = Math.Min(signed[k], StandingBuses.OthersKmh(Track, lane.PointAt(k * LimitStepM)));   // and slowly past a standing bus
                        }
                    }
                    for (int k = 0; k < cnt; k++) npcLimit[i][k] = Math.Min(n.SpeedKmh, signed[k] - n.MarginKmh) / 3.6;
                    if (Track.SightM > 0) for (int k = 0; k < cnt; k++) npcLimit[i][k] = Math.Min(npcLimit[i][k], (Sight.SafeKmh(Track.SightM) - n.MarginKmh) / 3.6);   // the others drive by what they see too
                    npcTop[i] = 0; foreach (var v in npcLimit[i]) npcTop[i] = Math.Max(npcTop[i], v);   // the fastest it will ever drive
                }
                npcLaneIx[i] = IxOf(laneIx, n.Lane); yieldId[i] = new int[n.Yields.Count];
                for (int m = 0; m < n.Yields.Count; m++) yieldId[i][m] = IxOf(pointIx, (n.Yields[m].To, n.Yields[m].At.X, n.Yields[m].At.Y));
                yieldS[i] = new double[n.Yields.Count]; yieldOn[i] = new bool[n.Yields.Count];
                for (int m = 0; m < n.Yields.Count; m++)
                {
                    double sp = lane.ProjectS(n.Yields[m].At);
                    yieldS[i][m] = sp; yieldOn[i][m] = Vec2.Distance(lane.PointAt(sp), n.Yields[m].At) <= 2;
                }
                // Where to wait for each point: before the first point of the same crossing. A car giving way at a
                // crossroads waits at its line until both directions are clear; checking each lane on its own let it
                // pull out across the near lane to wait for the far one, parked in the path of traffic it had just
                // let by (2026-12-14, two cars at 2.5 m in the bigger town).
                yieldWaitS[i] = new double[n.Yields.Count];
                for (int m = 0; m < n.Yields.Count; m++)
                {
                    double w = yieldS[i][m];
                    for (int m2 = 0; m2 < n.Yields.Count; m2++)
                        if (yieldOn[i][m2] && Math.Abs(yieldS[i][m2] - yieldS[i][m]) < 12) w = Math.Min(w, yieldS[i][m2]);
                    yieldWaitS[i][m] = w;
                }
                stopS[i] = new double[n.Stops.Count]; stopOn[i] = new bool[n.Stops.Count];
                for (int m = 0; m < n.Stops.Count; m++)
                {
                    double sp = lane.ProjectS(n.Stops[m].At);
                    stopS[i][m] = sp; stopOn[i][m] = Vec2.Distance(lane.PointAt(sp), n.Stops[m].At) <= 3;
                }
            }
        }

        void UpdateNpcs()
        {
            if (npcS == null) { npcS = new double[Npcs.Length]; npcV = new double[Npcs.Length]; npcPull = new double[Npcs.Length]; for (int i = 0; i < Npcs.Length; i++) { npcS[i] = spec[i].S0; npcV[i] = spec[i].Careful ? 0 : spec[i].SpeedKmh / 3.6; } npcGoing = new int[Npcs.Length]; for (int i = 0; i < Npcs.Length; i++) npcGoing[i] = -1; npcNextStop = new int[Npcs.Length]; npcDwell = new double[Npcs.Length]; npcBlocked = new bool[Npcs.Length]; npcHeld = new bool[Npcs.Length]; npcTarget = new double[Npcs.Length]; for (int i = 0; i < Npcs.Length; i++) npcTarget[i] = double.NaN; CacheNpcPoints(); maxTop = 0; foreach (var v in npcTop) maxTop = Math.Max(maxTop, v); }   // careful NPCs pull away from standstill
            BuildNpcCells();
            for (int i = 0; i < Npcs.Length; i++)
            {
                var n = spec[i]; var lane = Track.Lanes[n.Lane];
                if (UpdateLoose(i)) continue;
                if (n.Careful || (npcOwn != null && npcOwn[i])) { UpdateCareful(i, n, lane); continue; }
                double t = Time, v = n.SpeedKmh / 3.6;
                bool active = t >= n.SpawnT;
                double s = n.S0 + v * Math.Max(0, t - n.SpawnT);
                if (!lane.IsRing && s > lane.Length) active = false;                 // left the map
                Npcs[i] = new NpcState { Id = n.Id, Active = active, S = s, Speed = v, Pos = lane.PointAt(s), Turn = TurnAhead(lane, s) };
            }
        }

        static double TangentAngle(Lane lane, double s)
        {
            double a = Math.Max(0, Math.Min(lane.Length - 0.2, s)), b = a + 0.2;
            if (lane.IsRing) b %= lane.Length;
            Vec2 d = lane.PointAt(b) - lane.PointAt(a);
            return Math.Atan2(d.Y, d.X);
        }

        /// <summary>Left, right or off: how the lane bends over the next 35 m (ahead of the turn, and through it
        /// until the last 45°). Positive heading change is to the left in track coordinates.</summary>
        public static Indicator TurnAhead(Lane lane, double s, Indicator now = Indicator.Off)
        {
            if (lane.IsRing) return Indicator.Off;   // roundabouts: the planner's business, not a lane's shape
            if (lane.StraightFor(s, 36)) return Indicator.Off;   // most cars, most of the time
            double h0 = TangentAngle(lane, s), best = 0;
            for (double d = 2; d <= 35; d += 3)
            {
                if (s + d > lane.Length) break;
                double dh = TangentAngle(lane, s + d) - h0;
                while (dh > Math.PI) dh -= 2 * Math.PI; while (dh < -Math.PI) dh += 2 * Math.PI;
                if (Math.Abs(dh) > Math.Abs(best)) best = dh;
            }
            // Already blinking that way: until the car is nearly straight again, as the stalk cancels itself.
            double left = now == Indicator.Left ? 0.2 : Math.PI / 4, right = now == Indicator.Right ? 0.2 : Math.PI / 4;
            return best > left ? Indicator.Left : best < -right ? Indicator.Right : Indicator.Off;
        }

        /// <summary>The indicator of a car at s on its way. At a roundabout what the lane's shape says is wrong - it swings right
        /// on the way in and left all round it - and a learner reads these lamps. So as the rule has it: right on the way in
        /// when it leaves at the first exit, left when it goes most of the way round, nothing for straight on, and always
        /// right once it has passed the exit before its own (TrF 3 kap. 65 §: in good time, plain and unmistakable).</summary>
        Indicator Blink(Lane lane, double s, Indicator now)
        {
            if (lane.IsRing) return Indicator.Off;
            List<RingPass> passes;
            if (!ringPasses.TryGetValue(lane, out passes)) ringPasses[lane] = passes = RingPassesOf(lane);
            foreach (var r in passes)
            {
                if (s < r.In - 36 || s > r.Out + 4) continue;
                if (r.Sweep < 1.9 || s > r.Out - 13) return s < r.In - 30 ? Indicator.Off : Indicator.Right;
                return r.Sweep > 3.6 && s > r.In - 30 ? Indicator.Left : Indicator.Off;
            }
            return TurnAhead(lane, s, now);
        }

        struct RingPass { public double In, Out, Sweep; }   // metres along the lane; radians round the ring
        readonly Dictionary<Lane, List<RingPass>> ringPasses = new Dictionary<Lane, List<RingPass>>();

        List<RingPass> RingPassesOf(Lane lane)
        {
            var found = new List<RingPass>();
            foreach (var ring in Track.Lanes.Values)
            {
                if (!ring.IsRing) continue;
                double near = lane.ProjectS(ring.Center);
                if (Vec2.Distance(lane.PointAt(near), ring.Center) > ring.Radius + 1) continue;
                // A way that comes back to the same roundabout later passes it again: look at the whole of it.
                double from = -1, last = 0, turned = 0;
                for (double u = 0; u <= lane.Length + 1; u += 1)
                {
                    Vec2 d = lane.PointAt(Math.Min(u, lane.Length)) - ring.Center; double a = Math.Atan2(d.Y, d.X);
                    bool on = d.Length < ring.Radius + 1.5 && u <= lane.Length;
                    if (on && from < 0) { from = u; turned = 0; }
                    else if (on) { double t = a - last; while (t > Math.PI) t -= 2 * Math.PI; while (t < -Math.PI) t += 2 * Math.PI; turned += t; }
                    else if (from >= 0) { if (turned > 0.4) found.Add(new RingPass { In = from, Out = u - 1, Sweep = turned }); from = -1; }
                    last = a;
                }
            }
            found.Sort((x, y) => x.In.CompareTo(y.In));
            return found;
        }

        /// <summary>Is NPC k's own lane going through point p (within 2 m)? If so, how far along it p lies.</summary>
        bool Through(int k, Vec2 p, out double sAt)
        {
            // Lanes and yield points are fixed, so the answer is too: measured once per (lane, point).
            var key = (spec[k].Lane, p.X, p.Y);
            KeyValuePair<double, bool> hit;
            if (!throughCache.TryGetValue(key, out hit))
            {
                var lane = Track.Lanes[spec[k].Lane];
                double s0 = lane.ProjectS(p);
                // TurnReachM, not 2: a car turning at the corner passes 2-5 m from the point (see ApproachesAt).
                hit = new KeyValuePair<double, bool>(s0, Vec2.Distance(lane.PointAt(s0), p) <= TurnReachM);
                throughCache[key] = hit;
            }
            sAt = hit.Key;
            return hit.Value;
        }
        readonly Dictionary<(string, double, double), KeyValuePair<double, bool>> throughCache = new Dictionary<(string, double, double), KeyValuePair<double, bool>>();
        readonly Dictionary<(string, string, double, double), bool> sameTrafficCache = new Dictionary<(string, string, double, double), bool>();

        /// <summary>Seconds until NPC k's front reaches p along its own lane; 0 if it is on it now, +inf if it has
        /// passed p or does not go there.</summary>
        double ArrivalS(int k, double sAt)
        {
            var lane = Track.Lanes[spec[k].Lane];
            double ahead = sAt - Npcs[k].S;
            if (lane.IsRing) { double L = lane.Length; ahead = ((ahead % L) + L) % L; }
            if (ahead < -NpcCarLength) return double.PositiveInfinity;   // clear of it
            if (ahead < NpcCarLength * 0.8) return 0;                    // on it - queued there or not (2026-12-22: a
                                                                         // car stuck in a queue on the point was "not
                                                                         // coming", and one turned into it)
            // Standing right behind something (the learner in the junction, say): it is not coming yet. Nor is one
            // standing at its red light: a left-turner who had to finish its turn after the light changed waited in
            // the crossroads for cars held at red, while the green side waited for it - locked up (2026-12-22).
            if (npcBlocked != null && npcBlocked[k]) return double.PositiveInfinity;
            if (npcHeld != null && npcHeld[k]) return double.PositiveInfinity;
            // A car going slower than it wants to (pulling away, or behind someone) will speed up: assume it does, at
            // full acceleration up to its own speed - so a yielding car neither pulls out in front of one that is
            // speeding up nor waits for ever for one standing still far up the road.
            // Its own acceleration (2026-12-22: drivers differ, 1.2-2.6 m/s²; assuming 2.0 let a brisk one arrive early).
            double acc = spec[k].AccelMps2;
            double dist = ahead - NpcCarLength * 0.8, v0 = Npcs[k].Speed, vmax = Math.Max(v0, spec[k].SpeedKmh / 3.6);
            double tAcc = (vmax - v0) / acc, dAcc = v0 * tAcc + 0.5 * acc * tAcc * tAcc;
            if (dist <= dAcc) return (-v0 + Math.Sqrt(v0 * v0 + 2 * acc * dist)) / acc;
            return tAcc + (dist - dAcc) / Math.Max(vmax, 0.5);
        }

        /// <summary>The careful driver's ceiling on speed for what is ahead on its own lane.</summary>
        const double NpcCarLength = 4.5, NpcAccel = 2.0, NpcBrake = 4.0, NpcComfortBrake = 2.5, NpcCornerAccel = 2.5;
        // The town's living traffic (the ones that come back) brakes for a bend early and gently, and squeezes the
        // throttle instead of stamping on it: the pull grows by NpcSqueeze m/s² a second, and eases off as it gets up
        // to speed (Kirill, 2026-12-23, "more natural while turning"). Stopping for others is as firm as ever, and
        // because a squeezed start takes a moment longer, it asks for NpcSqueezeGapS more before it goes.
        const int NpcFarEvery = 3; const double NpcFarM = 150;
        const double NpcBendBrake = 1.7, NpcSqueeze = 4.5, NpcEaseOffS = 0.8, NpcSqueezeGapS = 0.4;

        /// <summary>Is the learner, pointing h, moving with one of the streams of traffic NPC n yields to at p?</summary>
        bool EgoIsTrafficOf(NpcSpec n, Vec2 p, Vec2 h)
        {
            bool any = false;
            foreach (var y in n.Yields)
            {
                if (y.To == "ego" || Vec2.Distance(y.At, p) > 0.5) continue;
                any = true;
                Lane b = Track.Lanes[y.To];
                Vec2 db = Dir(b, b.ProjectS(p));
                if (h.X * db.X + h.Y * db.Y > 0.5) return true;
            }
            return !any;   // an "ego" yield with no lane beside it: as before, any learner heading there
        }

        /// <summary>Is the learner moving, and does the way its wheels point take its nose into this lane ahead of s
        /// within the next 10 m?</summary>
        bool EgoTurnsAcross(Lane lane, double s)
        {
            if (Ego.Speed < 0.5 || Math.Abs(Ego.SteerAngle) < 0.08) return false;
            Vec2 at = Ego.Pos; double h = Ego.Heading, k = Math.Tan(Ego.SteerAngle) / 2.7;
            if (Vec2.Distance(at, lane.PointAt(Math.Min(s, lane.Length))) > 25) return false;
            for (double u = 0; u <= 10; u += 1)
            {
                Vec2 q = at + new Vec2(Math.Cos(h), Math.Sin(h)) * 3.0; double sq = lane.ProjectS(q);
                if (sq > s && sq < s + 25 && Vec2.Distance(lane.PointAt(sq), q) < 1.5) return true;
                at = at + new Vec2(Math.Cos(h), Math.Sin(h)); h += k;
            }
            return false;
        }

        static Vec2 Dir(Lane lane, double s) { double a = TangentAngle(lane, s); return new Vec2(Math.Cos(a), Math.Sin(a)); }

        /// <summary>Is a car on laneId, where it passes p, traffic of baseId? Yes if it is that lane, or if its own lane
        /// runs through p (within 2 m) going the same way baseId goes there - a route that turns onto a street, or
        /// off it later, is that street's traffic while it is on it.</summary>
        bool SameTrafficAt(string laneId, string baseId, Vec2 p)
        {
            if (laneId == baseId) return true;
            var key = (laneId, baseId, p.X, p.Y);   // all three fixed: measured once
            bool same;
            if (sameTrafficCache.TryGetValue(key, out same)) return same;
            same = SameTrafficUncached(laneId, baseId, p);
            sameTrafficCache[key] = same;
            return same;
        }

        /// <summary>For a careful NPC giving way at p: is a car on laneId traffic of baseId there? SameTrafficAt, or it
        /// comes along baseId and turns off at that very corner - its arc passes within TurnReachM of p (a 7 m left
        /// turn passes 2.9 m away, a 5.5 m right turn 2.3 m) - into the giving-way car's way. A car turning left off
        /// the main road into the side street pulled straight across the side-street car waiting there before
        /// (2026-12-22, found once drivers' timings started to vary). The learner's rules keep SameTrafficAt: for
        /// them a car that turns off before the point is no conflict.</summary>
        bool ApproachesAt(string laneId, string baseId, Vec2 p)
        {
            if (SameTrafficAt(laneId, baseId, p)) return true;
            var key = (laneId, baseId, p.X, p.Y);
            bool hit;
            if (approachCache.TryGetValue(key, out hit)) return hit;
            Lane a = Track.Lanes[laneId], b = Track.Lanes[baseId];
            hit = false;
            if (!a.IsRing)
            {
                double sb = b.ProjectS(p), sa = a.ProjectS(p);
                Vec2 q = b.PointAt(Math.Max(0, sb - 8));   // 8 m before the point, on the main road
                double sq = a.ProjectS(q);
                Vec2 da = Dir(a, sq), db = Dir(b, Math.Max(0, sb - 8));
                hit = Vec2.Distance(a.PointAt(sq), q) < 1.0 && da.X * db.X + da.Y * db.Y > 0.9
                    && sa > sq && Vec2.Distance(a.PointAt(sa), p) <= TurnReachM;
            }
            approachCache[key] = hit;
            return hit;
        }
        readonly Dictionary<(string, string, double, double), bool> approachCache = new Dictionary<(string, string, double, double), bool>();
        // 5 m: two left turns that cross in the middle (one off the main road, one out of the side street) pass 4.8 m from
        // the point where the second joins the main road (2026-12-22, Kvarteret, 0.6 m between them at 3.5).
        const double TurnReachM = 5.0;

        bool SameTrafficUncached(string laneId, string baseId, Vec2 p)
        {
            Lane a = Track.Lanes[laneId], b = Track.Lanes[baseId];
            if (a.IsRing) return false;   // b may be a roundabout's ring: a route rounding it is ring traffic there
            double sa = a.ProjectS(p), sb = b.ProjectS(p);
            if (Vec2.Distance(a.PointAt(sa), p) > 2.0) return false;
            Vec2 da = Dir(a, sa), db = Dir(b, sb);
            return da.X * db.X + da.Y * db.Y > 0.7;   // within ~45°: a car already rounding the corner still counts
        }

        /// <summary>Is NPC k's way part of the traffic a give-way point is for, and through it - and if so, where along it?
        /// Asked for every car near every junction every step, so it is looked up by numbers, not by names.</summary>
        bool Heads(int k, int point, NpcYield y, out double sAt)
        {
            long key = ((long)npcLaneIx[k] << 32) | (uint)point;
            double at;
            if (!heads.TryGetValue(key, out at))
            {
                at = ApproachesAt(spec[k].Lane, y.To, y.At) && Through(k, y.At, out at) ? at : double.NaN;
                heads[key] = at;
            }
            sAt = at;
            return !double.IsNaN(at);
        }
        readonly Dictionary<long, double> heads = new Dictionary<long, double>();
        int[] npcLaneIx; int[][] yieldId;
        readonly Dictionary<string, int> laneIx = new Dictionary<string, int>();
        readonly Dictionary<(string, double, double), int> pointIx = new Dictionary<(string, double, double), int>();

        static int IxOf<T>(Dictionary<T, int> ix, T key)
        {
            int n; if (!ix.TryGetValue(key, out n)) { n = ix.Count; ix[key] = n; }
            return n;
        }

        /// <summary>May a respawning NPC drive in at the start of its way now? Nobody standing within EntryClearM of
        /// that point, the learner not within EntryEgoClearM (a car never appears out of nothing in front of them), and
        /// nothing else drove in there within EntrySpacingS.</summary>
        bool EntryClear(int i, NpcSpec n, Lane lane, out long key)
        {
            Vec2 p = lane.PointAt(n.S0);
            key = NpcKey((int)Math.Floor(p.X * 2), (int)Math.Floor(p.Y * 2));
            double last;
            if (entryUsed.TryGetValue(key, out last) && Time - last < EntrySpacingS) return false;
            if (Vec2.Distance(Ego.Pos, p) < EntryEgoClearM) return false;
            foreach (int k in Near(p, EntryClearM + spec[i].LengthM))
            {
                if (k == i || !Npcs[k].Active) continue;
                if (Vec2.Distance(Npcs[k].Pos, p) < EntryClearM + Math.Max(0, spec[k].LengthM - NpcCarLength)) return false;
            }
            return true;
        }

        /// <summary>The speed from which gentle braking still stops within gap.</summary>
        static double StopBy(double gap) { return Math.Sqrt(2 * NpcComfortBrake * Math.Max(0, gap)); }

        void UpdateCareful(int i, NpcSpec n, Lane lane)
        {
            if (n.RespawnS > 0)
            {
                if (npcIn == null) { npcIn = new bool[Npcs.Length]; npcGoneAt = new double[Npcs.Length]; for (int q = 0; q < npcGoneAt.Length; q++) npcGoneAt[q] = double.NaN; }
                if (!npcIn[i] && npcStart[i] > 0 && double.IsNaN(npcGoneAt[i]))
                {
                    // On the road from the start, at an easy speed for where it is.
                    npcIn[i] = true; npcS[i] = Math.Min(npcStart[i], lane.Length - 1);
                    npcV[i] = 0.8 * (npcLimit[i] != null ? npcLimit[i][Math.Min(npcLimit[i].Length - 1, (int)(npcS[i] / LimitStepM))] : n.SpeedKmh / 3.6);
                }
                if (!npcIn[i])
                {
                    double due = double.IsNaN(npcGoneAt[i]) ? n.SpawnT + npcShift[i] : npcGoneAt[i] + n.RespawnS + npcShift[i];
                    long key;
                    if (Time < due || !EntryClear(i, n, lane, out key))
                    {
                        Npcs[i] = new NpcState { Id = n.Id, Active = false, S = n.S0, Speed = 0, Pos = lane.PointAt(n.S0) };
                        return;
                    }
                    entryUsed[key] = Time;
                    // Back again: where to this time. Its own way or one of its others, drawn from the run's seed.
                    if (n.RespawnS > 0 && !double.IsNaN(npcGoneAt[i]) && Track.Npcs[i].Alts.Count > 0)
                    {
                        var home = Track.Npcs[i]; int pick = (int)(variety.Next() * (home.Alts.Count + 1));
                        var next = pick == 0 || pick > home.Alts.Count ? home : home.Alts[pick - 1];
                        if (next != spec[i]) { spec[i] = n = next; lane = Track.Lanes[n.Lane]; CacheNpc(i); maxTop = Math.Max(maxTop, npcTop[i]); }
                    }
                    npcIn[i] = true; npcS[i] = n.S0; npcV[i] = 0; npcPull[i] = 0; npcNextStop[i] = 0; npcDwell[i] = 0; npcGoing[i] = -1; npcBlocked[i] = false; npcTarget[i] = double.NaN;
                }
            }
            bool active = Time >= n.SpawnT || npcStart[i] > 0;
            double s = npcS[i], v = npcV[i];
            if (!active) { Npcs[i] = new NpcState { Id = n.Id, Active = false, S = s, Speed = v, Pos = lane.PointAt(s) }; return; }
            // Far from the learner, a driver looks around every third step (0.06 s) and holds its last choice of speed in
            // between. Nobody can see the difference out there, and looking around is nearly all a step costs: this is
            // what lets a phone keep a whole town moving. Near the learner everyone looks every step.
            if (n.RespawnS > 0 && n.Stops.Count == 0 && (Tick + i) % NpcFarEvery != 0 && !double.IsNaN(npcTarget[i])
                && Vec2.Distance(Npcs[i].Pos, Ego.Pos) > NpcFarM) { MoveNpc(i, n, lane, s, v, npcTarget[i]); return; }
            double front = s + NpcCarLength * 0.8, limit = n.SpeedKmh / 3.6;
            var lim = npcLimit[i];
            if (lim != null)
            {
                // The limit here, and any lower one ahead it must be down to by the time it gets there.
                int k0 = Math.Max(0, Math.Min(lim.Length - 1, (int)(front / LimitStepM)));
                limit = Math.Min(limit, lim[k0]);
                for (int k = k0 + 1; k < lim.Length && (k - k0) * LimitStepM < 120; k++)
                    if (lim[k] < limit) limit = Math.Min(limit, Math.Sqrt(lim[k] * lim[k] + 2 * NpcComfortBrake * ((k * LimitStepM) - front)));
            }

            // A bus at its stops: pull in and stand there wait_s, then go on to the next.
            if (npcNextStop[i] < n.Stops.Count)
            {
                var st = n.Stops[npcNextStop[i]];
                double sp = stopS[i][npcNextStop[i]], toStop = sp - front;
                if (!stopOn[i][npcNextStop[i]] || toStop < -2) npcNextStop[i]++;   // not on its way, or passed
                else if (toStop < 0.6 && v < 0.2)
                {
                    if (npcDwell[i] <= 0) npcDwell[i] = st.WaitS;
                    npcDwell[i] -= Dt;
                    if (npcDwell[i] <= 0) npcNextStop[i]++;
                    else limit = 0;
                }
                else limit = Math.Min(limit, StopBy(toStop));
            }
            // Speed bumps ahead: over them at BumpKmh, slowing gently on the way.
            var lc = CacheFor(n.Lane, lane);
            for (int bk = 0; bk < Track.Bumps.Count; bk++)
            {
                if (!lc.BumpOn[bk]) continue;
                double d = lc.BumpS[bk] - front;
                if (d < -n.LengthM - 1 || d > 60) continue;
                double vb = Bump.BumpKmh / 3.6;
                limit = Math.Min(limit, Math.Sqrt(vb * vb + 2 * NpcComfortBrake * Math.Max(0, d)));
            }

            bool heldByLight = false;
            // Signals whose stop line lies across this lane, ahead: stop on red and red+yellow, and on yellow
            // unless already too close to stop - the same judgement the learner is held to.
            for (int k = 0; k < Track.Signals.Count; k++)
            {
                // The line has to lie across this lane, not just near it: on a two-way street the oncoming
                // direction's stop line is 3.5 m away and belongs to someone else.
                if (!lc.SigOn[k]) continue;
                double sl = lc.SigS[k];
                if (sl < front - 0.5)
                {
                    if (npcGoing[i] == k) npcGoing[i] = -1;
                    // Just over the line on green, nose not yet in the junction: still not into it while someone is
                    // crossing it - a car that was queued over its own line when the lights changed, say. A car whose
                    // nose is already in drives on, so two cars cannot hold each other up in there.
                    if (Lights[k] == SignalLight.Green && sl > front - 6.5)
                    {
                        var box = SignalBox(k);
                        if (box != null && !box.Contains(lane.PointAt(Math.Min(front, lane.Length))) && SignalBoxBusy(k, i, lc.SigDir[k])) limit = Math.Min(limit, StopBy(0.2));
                    }
                    continue;
                }
                double gap = sl - front - 0.8;
                SignalLight l = Lights[k];
                if (l == SignalLight.Green)
                {
                    // Green, but not into a junction someone is still crossing: wait at the line until it is clear.
                    // Only looked at once stopping there could slow it (like the give-way points below): this scan of
                    // everyone, for every light on a route kilometres long, was a third of the big town's cost.
                    if (gap > -0.5 && npcGoing[i] != k && StopBy(gap) < limit && SignalBoxBusy(k, i, lc.SigDir[k])) limit = Math.Min(limit, StopBy(gap));
                    continue;
                }
                // Too close to stop when it turned yellow: drive on, and do not then brake in the junction at red.
                if (npcGoing[i] == k) continue;
                // A car crawling up a queue (2026-12-13: 3 km/h, 0.3 m from the line, behind a learner turning left) can
                // always stop; the reaction-distance sum called that "too close" and it drove through on red later.
                if (l == SignalLight.Yellow && v > 2.5 && gap < v * SignalReactionS + v * v / (2 * SignalStopDecel)) { npcGoing[i] = k; continue; }
                limit = Math.Min(limit, StopBy(gap));
                if (gap < 15) heldByLight = true;
            }
            npcHeld[i] = heldByLight && v < 2.0;
            // Crossings: wait while anyone is on the crossing or at its kerb edge.
            for (int pk = 0; pk < lc.PedRule.Length; pk++)
            {
                double sz = lc.PedS[pk];
                if (sz < front - 3 || StopBy(sz - 3 - front) >= limit) continue;   // passed, or too far off to matter yet
                if (someoneOn[lc.PedRule[pk]]) limit = Math.Min(limit, StopBy(sz - 3 - front));
            }
            // Bends ahead: slow to a speed the corner allows (2.5 m/s² sideways), braking gently on the way in.
            bool living = n.RespawnS > 0;
            double bendBrake = living ? NpcBendBrake : NpcComfortBrake;
            double bendLook = living ? Math.Min(115, Math.Max(15, v * v / (2 * NpcBendBrake) + 9)) : 45;
            if (!lane.IsRing && !lane.StraightFor(s, bendLook + 4))
                for (double d = 0; d <= bendLook && s + d + 3 <= lane.Length; d += 3)
                {
                    double dh = TangentAngle(lane, s + d + 3) - TangentAngle(lane, s + d);
                    while (dh > Math.PI) dh -= 2 * Math.PI; while (dh < -Math.PI) dh += 2 * Math.PI;
                    double k = Math.Abs(dh) / 3.0;
                    if (k < 0.01) continue;
                    double vc = Math.Sqrt(NpcCornerAccel / k);
                    limit = Math.Min(limit, Math.Sqrt(vc * vc + 2 * bendBrake * Math.Max(0, d - NpcCarLength * 0.5)));
                }
            // Where it must let others go first (a left turn across oncoming traffic): wait 6 m short of the
            // point while anyone heading for it would get there within gap_s. Once the nose is past the waiting
            // place it is committed and goes - stopping in the other lane would be worse.
            for (int ym = 0; ym < n.Yields.Count; ym++)
            {
                var y = n.Yields[ym];
                // 6 m short (was 4): mid-turn at 4 m a left-turner's body stood 1.9 m from the oncoming lane's
                // middle, and a car on it passed within collision distance (2026-12-22, once cars chose their ways).
                double gapS = y.GapS + (living ? NpcSqueezeGapS : 0);
                double sp = yieldS[i][ym], wait = yieldWaitS[i][ym] - 6 - front;
                // Only just pulling out, its nose still short of the street, and the learner is on the way across: let the
                // learner finish, rather than meet it in the middle where neither can go on (2026-12-23, Kvarteret).
                if (y.To == "ego" && yieldOn[i][ym] && wait >= -2.5 && v < 4 && EgoTurnsAcross(lane, s)) limit = Math.Min(limit, StopBy(Math.Max(0, wait)));
                if (!yieldOn[i][ym] || wait < -0.5) continue;
                // Far enough ahead that stopping there allows at least the speed it is already held to: whoever is
                // coming cannot change anything this step, so do not look. Exact - the result is a min - and it is
                // what kept the bigger town affordable (yields were two thirds of a step).
                if (StopBy(wait) >= limit) continue;
                bool someone = false;
                if (y.To == "ego")
                {
                    Vec2 h = new Vec2(Math.Cos(Ego.Heading), Math.Sin(Ego.Heading)), d = y.At - Ego.Pos;
                    double along = d.X * h.X + d.Y * h.Y, side = Math.Abs(d.X * h.Y - d.Y * h.X);
                    someone = side < 3 && along > -4 && (along < 8 || along / Math.Max(Ego.Speed, 0.5) < gapS);
                    // Only if the learner is the traffic this car gives way to - driving along one of the lanes it
                    // yields to at this point. A learner waiting at their own give-way line, pointing across, is not
                    // (Kirill, 2026-12-11: the car with right of way stood waiting for him while he waited for it).
                    if (someone && !EgoIsTrafficOf(n, y.At, h)) someone = false;
                    // A learner standing still is letting it go (two cars turning left in front of each other at the
                    // lights, each waiting for the other, locked up in testing). Its own path check still stops it
                    // for a learner actually in the way.
                    if (someone && Math.Abs(Ego.Speed) < 0.5 && along < 6) someone = false;
                }
                else
                {
                    // Look gap_s plus the time it takes this car to stop ahead: one coming in fast first saw the other
                    // car only gap_s out, too close to stop at the line, and drove on as "committed" across its path
                    // (2026-12-22, 1.7 m in Storgatan once drivers' timings started to vary). Standing, it is gap_s.
                    double horizon = gapS + v / NpcComfortBrake;
                    foreach (int k in Near(y.At, horizon * maxTop + 15))
                    {
                        if (someone) break;
                        if (k == i || !Npcs[k].Active) continue;
                        // Cheap test first: a car more than gap_s at its top speed (plus slack) away cannot arrive in time.
                        double reach = horizon * Math.Max(npcTop[k], Npcs[k].Speed) + 15, ex = Npcs[k].Pos.X - y.At.X, ey = Npcs[k].Pos.Y - y.At.Y;
                        if (ex * ex + ey * ey > reach * reach) continue;
                        double sAt;
                        if (!Heads(k, yieldId[i][ym], y, out sAt)) continue;
                        // Not a car queued behind this one on its own way: it will only get there after it.
                        double sk = lane.ProjectS(Npcs[k].Pos);
                        if (sk < s && Vec2.Distance(lane.PointAt(sk), Npcs[k].Pos) < 1.0) continue;
                        someone = ArrivalS(k, sAt) < horizon;
                    }
                }
                if (someone) limit = Math.Min(limit, StopBy(wait));
            }
            // The car in front, with a 2 s gap: any other NPC ahead on this NPC's own path going the same way (a car
            // on another lane id shares the road before or after a turn), or the learner if they are on it. Anything
            // standing across the path - a car mid-turn - counts too, with no gap but a stop short of it.
            double lead = double.MaxValue, leadLen = NpcCarLength, leadV = 0;
            Vec2 myDir = Dir(lane, s);
            Vec2 here = lane.PointAt(Math.Min(s, lane.Length));
            // On a straight, where a car is along and beside the lane is plain arithmetic. (Ends included in StraightFor.)
            bool ruler = !lane.IsRing && s > 16 && s + 96 < lane.Length && lane.StraightFor(s - 15, 111);
            foreach (int k in Near(here, 85))
            {
                if (k == i || !Npcs[k].Active) continue;
                // Cheap test first: nothing beyond 85 m can be "the car in front" within the 80 m looked at.
                double dx = Npcs[k].Pos.X - here.X, dy = Npcs[k].Pos.Y - here.Y;
                if (dx * dx + dy * dy > 85 * 85) continue;
                if (Npcs[k].Loose)
                {
                    // Hit, and perhaps standing askew: any part of it in this lane is something to stop for.
                    double at = LooseAhead(k, lane, s) - s;
                    if (at < 80 && at - CarFrontM < lead - leadLen) { lead = at; leadLen = CarFrontM; leadV = Npcs[k].Speed; }
                    continue;
                }
                double ds;
                if (spec[k].Lane == n.Lane) { ds = Npcs[k].S - s; if (lane.IsRing && ds < 0) ds += lane.Length; }
                else
                {
                    double sk, off;
                    if (ruler)
                    {
                        double along = dx * myDir.X + dy * myDir.Y;
                        if (along < 0 && Npcs[k].Speed >= 1.0) continue;   // behind it
                        sk = s + along; off = Math.Abs(dx * myDir.Y - dy * myDir.X);
                    }
                    else { sk = lane.ProjectS(Npcs[k].Pos, s - 15, s + 95); off = Vec2.Distance(lane.PointAt(sk), Npcs[k].Pos); }
                    // Too far to the side for any of the tests below, its tail included.
                    if (off > (Npcs[k].Speed < 1.0 ? Math.Max(2.2, spec[k].LengthM + 2.6) : 2.2)) continue;
                    Vec2 kDir = Dir(Track.Lanes[spec[k].Lane], Npcs[k].S);
                    double same = myDir.X * kDir.X + myDir.Y * kDir.Y;
                    // Not on this path (an oncoming car is 3.5 m away in its own lane). A car on the path pointing any
                    // other way - mid-turn across it, or the wrong way round - is something to stop for.
                    // A car standing across the path counts by its whole body, not only its middle: one queued with its
                    // tail in the side street's lane was "not on the path" and a car drove past within 2 m (2026-12-22).
                    if (off > (same > 0.5 ? 2.2 : 1.8) && same <= 0.5 && Npcs[k].Speed < 1.0)
                    {
                        Vec2 tail = Npcs[k].Pos + kDir * (3.6 - spec[k].LengthM);
                        double st = lane.ProjectS(tail, s - 15, s + 95), ot = Vec2.Distance(lane.PointAt(st), tail);
                        if (ot < 2.6) { sk = st; off = 0; }
                    }
                    if (off > (same > 0.5 ? 2.2 : 1.8)) continue;
                    ds = sk - s;
                    if (ds > 0 && ds < 40) ds += same > 0.5 ? 0 : -2.0;
                }
                // A long vehicle ahead (a bus) reaches further back: measure to its rear, not a car's.
                if (ds > 0 && ds < 80 && ds - spec[k].LengthM < lead - leadLen) { lead = ds; leadLen = spec[k].LengthM; leadV = Npcs[k].Speed; }
            }
            double se = lane.ProjectS(Ego.Pos);
            if (Vec2.Distance(lane.PointAt(se), Ego.Pos) < 2.5 && se > s && se - s - NpcCarLength < lead - leadLen) { lead = se - s; leadLen = NpcCarLength; leadV = Math.Abs(Ego.Speed); }
            // The learner's position is its rear axle: halfway through a turn its nose can stand in this lane while that is
            // still in another. One stood there waiting and was driven into (2026-12-23, Kvarteret, about 1 run in 200).
            if (Vec2.Distance(here, Ego.Pos) < 60)
            {
                Vec2 ahead = new Vec2(Math.Cos(Ego.Heading), Math.Sin(Ego.Heading));
                // With solid cars it stops with its own nose short of the learner's side: 1.0 left it standing half inside.
                double off = CrashesOn ? CarFrontM + CarHalfWidth : 1.0;
                for (double u = 1.8; u <= 3.6; u += 0.9)
                {
                    Vec2 q = Ego.Pos + ahead * u; double sq = lane.ProjectS(q);
                    // The gap is kept to a rear end; here the nearest part of the learner's car is about a metre short of q.
                    if (sq > s && Vec2.Distance(lane.PointAt(sq), q) < 1.7 && sq - s - off < lead - leadLen) { lead = sq - s; leadLen = off; leadV = Math.Abs(Ego.Speed); }
                }
            }
            npcBlocked[i] = lead < double.MaxValue && lead - leadLen - 2.0 < 1.0 && v < 0.3;
            if (lead < double.MaxValue)
            {
                double gap = lead - leadLen - 2.0;
                limit = Math.Min(limit, Math.Min(StopBy(gap), gap / n.FollowS + 1.0));
                // Do not drive into a crossing it cannot get out of: where it gives way, a queue standing ahead with no
                // room for it beyond the point means waiting at its place short of it, not stopping across the other
                // street (2026-12-22, a left-turner stood with its tail in the oncoming lane).
                // The same at a corner it turns at with no one to give way to (a right turn off the main road): a
                // queue round the corner with no room for it means waiting before the bend, not standing with its tail
                // in the street it is leaving (2026-12-22, Storgatan, behind a learner stopped in the school street).
                if (leadV < 3.0 && !lane.IsRing && lead < 60 && !lane.StraightFor(s, 32))
                {
                    double bendFrom = -1, bendTo = -1;
                    for (double d = 0; d <= 30 && s + d + 1.5 <= lane.Length; d += 1.5)
                    {
                        double dh = TangentAngle(lane, s + d + 1.5) - TangentAngle(lane, s + d);
                        while (dh > Math.PI) dh -= 2 * Math.PI; while (dh < -Math.PI) dh += 2 * Math.PI;
                        if (Math.Abs(dh) > 0.06) { if (bendFrom < 0) bendFrom = d; bendTo = d + 1.5; }
                        else if (bendFrom >= 0) break;
                    }
                    double toBend = bendFrom - NpcCarLength * 0.8;   // from its nose
                    if (bendFrom >= 0 && toBend > -1.0 && lead - leadLen < bendTo + n.LengthM + 2.0)
                        limit = Math.Min(limit, StopBy(Math.Max(0, toBend)));
                }
                if (leadV < 3.0)   // standing, or crawling in a queue that may stop with it half across
                    for (int ym = 0; ym < n.Yields.Count; ym++)
                    {
                        if (!yieldOn[i][ym]) continue;
                        double wait = yieldWaitS[i][ym] - 6 - front;
                        // Up to 2 m past its waiting place: its nose is still short of the other street there.
                        if (wait < -2.0 || wait > 40) continue;
                        if (lead - leadLen < yieldS[i][ym] - s + n.LengthM + 3.0) limit = Math.Min(limit, StopBy(Math.Max(0, wait)));
                    }
            }

            npcTarget[i] = Math.Max(0, limit);
            MoveNpc(i, n, lane, s, v, npcTarget[i]);
        }

        /// <summary>One step towards the speed the driver chose, and along its lane.</summary>
        void MoveNpc(int i, NpcSpec n, Lane lane, double s, double v, double target)
        {
            if (v < target)
            {
                double pull = n.AccelMps2;
                if (n.RespawnS > 0) pull = npcPull[i] = Math.Min(Math.Min(pull, npcPull[i] + NpcSqueeze * Dt), 0.3 + (target - v) / NpcEaseOffS);
                v = Math.Min(target, v + pull * Dt);
            }
            else v = Math.Max(target, v - NpcBrake * Dt);
            if (v >= target) npcPull[i] = 0;
            s += v * Dt;
            if (lane.IsRing) s %= lane.Length;
            bool gone = !lane.IsRing && s > lane.Length;
            if (gone && n.RespawnS > 0) { npcIn[i] = false; npcGoneAt[i] = Time; if (n.VaryS > 0) npcShift[i] = variety.Next() * n.VaryS; }
            npcS[i] = s; npcV[i] = v;
            Npcs[i] = new NpcState { Id = n.Id, Active = !gone, S = s, Speed = v, Pos = lane.PointAt(Math.Min(s, lane.Length)), Turn = Blink(lane, s, n.RespawnS > 0 ? Npcs[i].Turn : Indicator.Off) };
        }

        /// <summary>Where a pedestrian is at time t: walking A->B, waiting, walking B->A, waiting, ... from spawn_t.
        /// Public and pure so a driver (or a test) can look ahead, as a real driver watches the kerb.</summary>
        public static PedestrianState PedestrianAt(PedestrianSpec p, double t)
        {
            var st = new PedestrianState { Id = p.Id };
            double since = t - p.SpawnT;
            Vec2 ab = p.B - p.A;
            if (since < 0) return Waiting(p, p.A, p.StrollA, ab, double.PositiveInfinity, -since);   // before their first walk
            int cycle = (int)Math.Floor(since / p.PeriodS);
            double phase = since - cycle * p.PeriodS, walk = p.WalkS;
            bool back = (cycle & 1) == 1;
            Vec2 from = back ? p.B : p.A, to = back ? p.A : p.B;
            Vec2 d = to - from;
            st.Heading = Math.Atan2(d.Y, d.X);
            if (phase < walk) { st.Active = true; st.Pos = from + d * (phase / walk); return st; }
            // At the far end until the next walk, which goes back the other way.
            return Waiting(p, to, back ? p.StrollA : p.StrollB, d * -1, phase - walk, p.PeriodS - phase);
        }

        /// <summary>Off the road between walks, at kerb point k. Without a stroll point: standing at the kerb, as
        /// before. With one: strolling along the pavement to it and back, then standing at the kerb facing the road
        /// for KerbS - a clear "I am about to cross" - and only then stepping out. Never Active: none of this is on
        /// the road, so no rule sees it.</summary>
        static PedestrianState Waiting(PedestrianSpec p, Vec2 k, Vec2? stroll, Vec2 next, double sinceArrived, double untilWalk)
        {
            var st = new PedestrianState { Id = p.Id, Pos = k, Heading = Math.Atan2(next.Y, next.X) };
            if (!stroll.HasValue || untilWalk <= PedestrianSpec.KerbS) return st;
            Vec2 q = stroll.Value, out_ = q - k;
            double dist = out_.Length, tq = dist / (p.SpeedKmh / 3.6);
            if (tq < 1e-6) return st;
            double toBack = untilWalk - PedestrianSpec.KerbS;              // time left to stroll back in
            double frac = Math.Min(1.0, Math.Min(sinceArrived, toBack) / tq);
            st.Pos = k + out_ * frac;
            bool goingOut = sinceArrived < toBack;
            if (frac < 1.0) st.Heading = goingOut ? Math.Atan2(out_.Y, out_.X) : Math.Atan2(-out_.Y, -out_.X);
            else st.Heading = Math.Atan2(out_.Y, out_.X);                   // at the far point: looking along the street
            return st;
        }

        /// <summary>Does the car point the way this rule's approach goes? Always true for a rule without a heading.</summary>
        bool HeadingOk(RuleSpec spec)
        {
            if (double.IsNaN(spec.HeadingDeg)) return true;
            double d = Ego.Heading * 180 / Math.PI - spec.HeadingDeg;
            d = ((d % 360) + 540) % 360 - 180;
            return Math.Abs(d) <= spec.HeadingTolDeg;
        }

        static double SegmentDistance(Vec2 p, Vec2 a, Vec2 b)
        {
            Vec2 ab = b - a, ap = p - a; double l2 = ab.X * ab.X + ab.Y * ab.Y;
            double k = l2 <= 0 ? 0 : Math.Max(0, Math.Min(1, (ap.X * ab.X + ap.Y * ab.Y) / l2));
            return Vec2.Distance(p, a + ab * k);
        }

        void UpdateSignals() { for (int i = 0; i < Lights.Length; i++) Lights[i] = Track.Signals[i].At(Time); }

        // Per rule: is anyone on that crossing or at its kerb? Asked by every car near it, so found once a step.
        bool[] someoneOn;
        void FindWhoIsCrossing()
        {
            if (someoneOn == null) someoneOn = new bool[Track.Rules.Count];
            for (int r = 0; r < someoneOn.Length; r++)
            {
                if (Track.Rules[r].Type != "must_yield_pedestrian") continue;
                var walk = Track.Zones[Track.Rules[r].WalkZone]; bool on = false;
                foreach (int k in crossers) if (Pedestrians[k].Active && walk.Contains(Pedestrians[k].Pos)) { on = true; break; }
                someoneOn[r] = on;
            }
        }

        void UpdatePedestrians()
        {
            foreach (int i in crossers) Pedestrians[i] = PedestrianAt(i, Time);
            if (Tick % LoopEvery == 0)
            {
                nearby.Clear();
                foreach (int i in loopers)
                {
                    var l = Track.Pedestrians[i].Loop;
                    double dx = Math.Max(0, Math.Max(l.Min.X - Ego.Pos.X, Ego.Pos.X - l.Max.X)), dy = Math.Max(0, Math.Max(l.Min.Y - Ego.Pos.Y, Ego.Pos.Y - l.Max.Y));
                    if (dx * dx + dy * dy < LoopNearM * LoopNearM) nearby.Add(i);
                }
            }
            foreach (int i in nearby) Pedestrians[i] = PedestrianAt(i, Time);
            FindWhoIsCrossing();
        }

        void AddFault(string rule, string fact, Severity sev, double measured = double.NaN, double speedKmh = double.NaN)
        {
            Faults.Add(new Fault { T = Time, RuleId = rule, FactId = fact, Severity = sev, SpeedKmh = double.IsNaN(speedKmh) ? Math.Abs(Ego.Speed) * 3.6 : speedKmh, Measured = measured });
        }

        /// <summary>Advance one fixed step with the given input.</summary>
        public void Step(VehicleInput input)
        {
            if (Done) return;
            input = input.Clamped();
            Recorder.Record(Tick, input);
            var before = Ego; var shown = input.Signal;
            input = Late(input);                               // an impaired drive: the car gets it late (ImpairedDrive.cs)
            if (HardCrash) { input = new VehicleInput(0, 1, 0); Braking = BrakeReason.None; Steering = false; }   // it is over: the instructor stops the car
            else if (InstructorOn || SteeringOn || PracticeAreaOn) input = WithInstructor(input);   // recorded above as the learner gave it
            if (sliding) SlideEgo(input); else Ego = VehicleModel.Step(Ego, input, Track.Friction, Dt, Params);
            DistanceM += Math.Abs(Ego.Speed) * Dt; if (Math.Abs(Ego.Speed) > 1 / 3.6) MovingS += Dt;
            if (CrashesOn) HitSolids(before); else if (obstacles != null) Solid(before);
            Tick++;
            UpdateSignals(); UpdatePedestrians(); UpdateNpcs();
            if (CrashesOn) HitCars(before);
            if (!HardCrash) { EvaluateRules(); WatchSignal(shown); CheckContacts(); }
            Metrics(input);
            EndOutside();
            Mix(Ego.Pos.X); Mix(Ego.Pos.Y); Mix(Ego.Heading); Mix(Ego.Speed); Mix(Ego.SteerAngle);
            if (sliding) { Mix(side); Mix(spin); }
            if (HardCrashOver) Finished = true;   // a lesson (LessonRun) and the two laps end here too
            else if (StopAtEndZone && Track.Zones[Track.EndZone].Contains(Ego.Pos) && Left == LeftArea.No) Finished = true;
            else if (Time >= Track.TimeoutS) TimedOut = true;
        }

        // ---- solid things beside the road (trees, lamp posts, houses)

        Obstacle[] obstacles; Dictionary<long, List<int>> obstacleCells; bool obstacleContact;
        const double ObstacleCell = 10.0, CarHalfWidth = 0.9, CarRearM = 0.9, CarFrontM = 3.6;

        /// <summary>Hand over what stands beside the road. Call once, before the first Step. A run with obstacles
        /// replays only with the same list: the count and every obstacle are mixed into StateHash, so a replay with a
        /// different list shows up as a different hash instead of silently agreeing.</summary>
        public void SetObstacles(IList<Obstacle> list)
        {
            if (Tick != 0) throw new InvalidOperationException("SetObstacles must be called before the first step");
            if (list == null || list.Count == 0) { obstacles = null; obstacleCells = null; return; }
            obstacles = new Obstacle[list.Count]; list.CopyTo(obstacles, 0);
            obstacleCells = new Dictionary<long, List<int>>();
            Mix(obstacles.Length);
            for (int i = 0; i < obstacles.Length; i++)
            {
                var o = obstacles[i];
                Mix(o.Center.X); Mix(o.Center.Y); Mix(o.Radius); Mix(o.IsBox ? o.HalfLength : 0); Mix(o.IsBox ? o.HalfWidth : 0);
                int x0 = (int)Math.Floor((o.Center.X - o.Radius) / ObstacleCell), x1 = (int)Math.Floor((o.Center.X + o.Radius) / ObstacleCell);
                int y0 = (int)Math.Floor((o.Center.Y - o.Radius) / ObstacleCell), y1 = (int)Math.Floor((o.Center.Y + o.Radius) / ObstacleCell);
                for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++)
                {
                    long key = ((long)x << 32) ^ (uint)y; List<int> l;
                    if (!obstacleCells.TryGetValue(key, out l)) obstacleCells[key] = l = new List<int>();
                    l.Add(i);
                }
            }
        }

        public int ObstacleCount { get { return obstacles == null ? 0 : obstacles.Length; } }

        /// <summary>The car ran into something: it stays where it was, stopped, and it counts as a crash - once per
        /// contact, like running into another car. A car already touching something (it could only get there by
        /// starting there) may move, so it can never be stuck.</summary>
        void Solid(VehicleState before)
        {
            if (Overlaps(Ego, 0) && !Overlaps(before, 0))
            {
                double impactKmh = Math.Abs(Ego.Speed) * 3.6;   // before it is stopped, or every crash reads 0 km/h
                Ego = new VehicleState { Pos = before.Pos, Heading = before.Heading, Speed = 0, Accel = 0, SteerAngle = Ego.SteerAngle };
                if (!obstacleContact) { obstacleContact = true; Collisions++; AddFault("collision", null, Severity.Critical, double.NaN, impactKmh); }
            }
            else if (obstacleContact && !Overlaps(Ego, 0.5)) obstacleContact = false;
        }

        /// <summary>Is the car's body (rear axle origin: 0.9 m behind it to 3.6 m ahead, 1.8 m wide), grown by margin,
        /// touching any obstacle?</summary>
        public bool Overlaps(VehicleState car, double margin)
        {
            if (obstacles == null) return false;
            Vec2 h = new Vec2(Math.Cos(car.Heading), Math.Sin(car.Heading)), n = new Vec2(-h.Y, h.X);
            Vec2 mid = car.Pos + h * ((CarFrontM - CarRearM) / 2);
            double hl = (CarFrontM + CarRearM) / 2 + margin, hw = CarHalfWidth + margin, reach = Math.Sqrt(hl * hl + hw * hw);
            int x0 = (int)Math.Floor((mid.X - reach) / ObstacleCell), x1 = (int)Math.Floor((mid.X + reach) / ObstacleCell);
            int y0 = (int)Math.Floor((mid.Y - reach) / ObstacleCell), y1 = (int)Math.Floor((mid.Y + reach) / ObstacleCell);
            for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++)
            {
                List<int> l;
                if (!obstacleCells.TryGetValue(((long)x << 32) ^ (uint)y, out l)) continue;
                foreach (int i in l)
                {
                    var o = obstacles[i];
                    if (Vec2.Distance(o.Center, mid) > o.Radius + reach) continue;
                    if (!o.IsBox)
                    {
                        Vec2 d = o.Center - mid;
                        double u = Math.Max(-hl, Math.Min(hl, d.X * h.X + d.Y * h.Y)), v = Math.Max(-hw, Math.Min(hw, d.X * n.X + d.Y * n.Y));
                        if (Vec2.Distance(o.Center, mid + h * u + n * v) < o.Radius) return true;
                    }
                    else if (BoxesOverlap(mid, h, hl, hw, o.Center, o.Axis, o.HalfLength, o.HalfWidth)) return true;
                }
            }
            return false;
        }

        static bool BoxesOverlap(Vec2 c1, Vec2 a1, double l1, double w1, Vec2 c2, Vec2 a2, double l2, double w2)
        {
            Vec2 n1 = new Vec2(-a1.Y, a1.X), n2 = new Vec2(-a2.Y, a2.X), d = c2 - c1;
            foreach (var ax in new[] { a1, n1, a2, n2 })
            {
                double r1 = l1 * Math.Abs(Dot(a1, ax)) + w1 * Math.Abs(Dot(n1, ax));
                double r2 = l2 * Math.Abs(Dot(a2, ax)) + w2 * Math.Abs(Dot(n2, ax));
                if (Math.Abs(Dot(d, ax)) > r1 + r2) return false;
            }
            return true;
        }

        static double Dot(Vec2 a, Vec2 b) { return a.X * b.X + a.Y * b.Y; }

        void Mix(double v)
        {
            long q = (long)Math.Round(v * 1000.0);              // millimetres / milli-units: absorbs last-bit float noise
            unchecked { for (int b = 0; b < 8; b++) { hash ^= (uint)((q >> (8 * b)) & 0xff); hash *= 0x01000193u; } }
        }

        /// <summary>Shortest distance from p to the car's centreline, rear bumper to front bumper (the car's origin is
        /// its rear axle, so the body runs from 0.9 m behind it to 3.6 m ahead).</summary>
        public double DistanceToCar(Vec2 p) { return DistanceToCar(Ego, p); }
        static double DistanceToCar(VehicleState car, Vec2 p, double ahead = 0)
        {
            Vec2 h = new Vec2(Math.Cos(car.Heading), Math.Sin(car.Heading));
            Vec2 a = car.Pos - h * 0.9, b = car.Pos + h * (3.6 + ahead), ab = b - a, ap = p - a;
            double t = Math.Max(0, Math.Min(1, (ap.X * ab.X + ap.Y * ab.Y) / (ab.X * ab.X + ab.Y * ab.Y)));
            return Vec2.Distance(p, a + ab * t);
        }

        void CheckContacts()
        {
            for (int i = 0; i < Pedestrians.Length; i++)
            {
                if (!Pedestrians[i].Active && !Pedestrians[i].OnPavement) { pedContact[i] = InstructorOn && DistanceToCar(Pedestrians[i].Pos) < 1.1; continue; }
                double d = DistanceToCar(Pedestrians[i].Pos);
                // With an instructor's brake, someone walking up to a standing car has not been hit by it.
                if (InstructorOn && d < 1.1 && Math.Abs(Ego.Speed) <= StopSpeed) { pedContact[i] = true; continue; }
                // Its own fault id, not "collision": hitting a person ends a driving lesson on the spot (LessonRun).
                if (d < 1.1 && !pedContact[i]) { pedContact[i] = true; Collisions++; AddFault(HitPedestrian, null, Severity.Critical); }
                else if (d > 2.0) pedContact[i] = false;
            }
            for (int i = 0; i < Npcs.Length; i++)
            {
                if (!Npcs[i].Active) { contact[i] = false; continue; }
                double d = Vec2.Distance(Ego.Pos, Npcs[i].Pos);
                if (spec[i].LengthM > 6)
                {
                    // A bus is long: the learner can run into its side or back far from its reference point. Measure
                    // from the middle of the learner's car to the bus's body line, and count contact a bit closer.
                    var ln = Track.Lanes[spec[i].Lane]; double sN = Npcs[i].S;
                    Vec2 fr = ln.PointAt(Math.Min(ln.Length, sN + 3.6)), rr = ln.PointAt(Math.Max(0, sN + 3.6 - spec[i].LengthM));
                    Vec2 m = Ego.Pos + new Vec2(Math.Cos(Ego.Heading), Math.Sin(Ego.Heading)) * 1.35;
                    d = SegmentDistance(m, rr, fr) + 0.5;
                }
                if (CrashesOn) { }   // two bodies that touch, not two points that are close (Crash.cs)
                else if (d < CollisionDist && !contact[i]) { contact[i] = true; Collisions++; AddFault("collision", null, Severity.Critical); }
                else if (d >= CollisionDist * 1.5) contact[i] = false;
                if (d < NearMissDist && !nearMiss[i]) { nearMiss[i] = true; NearMisses++; }
            }
        }

        Dictionary<string, int> signalIx;
        int SignalIndex(string id)
        {
            if (signalIx == null) { signalIx = new Dictionary<string, int>(); for (int k = Track.Signals.Count - 1; k >= 0; k--) signalIx[Track.Signals[k].Id] = k; }
            int at; return id != null && signalIx.TryGetValue(id, out at) ? at : -1;
        }

        void EvaluateRules()
        {
            bool underLimit = false;
            for (int k = 0; k < rs.Length; k++)
            {
                var spec = Track.Rules[k]; var st = rs[k];
                if (spec.Type == "max_speed")
                {
                    bool inZ = Track.Zones[spec.Zone].Contains(Ego.Pos);
                    if (inZ && Math.Abs(Ego.Speed) > 5 / 3.6) underLimit = true;
                    if (!inZ) { st.Over = 0; st.Faulted = false; }
                    else if (Math.Abs(Ego.Speed) * 3.6 > spec.Kmh + spec.ToleranceKmh)
                    {
                        st.Over += Dt;
                        if (st.Over >= 0.5 && !st.Faulted) { st.Faulted = true; if (!SpeedCharged) { AddFault(spec.Id, spec.FactId, spec.Severity); speedFaultAt = Time; } }
                    }
                    else st.Over = 0;
                }
                else if (spec.Type == "must_yield")
                {
                    // Judged once per visit to the zone: on entry, or - with a heading - the first moment inside while
                    // the car points that approach's way (a left turn swings into its zone gradually).
                    bool inZ = Track.Zones[spec.Zone].Contains(Ego.Pos);
                    if (!inZ) st.Stopped = false;
                    else if (!st.Stopped && HeadingOk(spec)) { st.Stopped = true; CheckYield(spec); }
                    st.InZone = inZ;
                }
                else if (spec.Type == "must_stop_at_signal")
                {
                    // VMF 3 kap. 6 §. Judged as the front bumper crosses into `zone` (the stop line onwards):
                    // red or red+yellow -> the rule's severity; yellow -> YellowSeverity, but only if the car could
                    // have stopped when the light turned (distance to the line vs. reaction + braking at 3.5 m/s²).
                    int si = SignalIndex(spec.Signal);
                    SignalLight light = Lights[si];
                    var zone = Track.Zones[spec.Zone];
                    Vec2 front = Ego.Pos + new Vec2(Math.Cos(Ego.Heading), Math.Sin(Ego.Heading)) * 3.6;
                    if (light == SignalLight.Yellow && st.Light == SignalLight.Green)
                    {
                        double v = Math.Abs(Ego.Speed), need = v * SignalReactionS + v * v / (2 * SignalStopDecel);
                        st.CouldStop = zone.DistanceTo(front) > need;
                    }
                    st.Light = light;
                    bool inZ = zone.Contains(front) || zone.Contains(Ego.Pos);
                    if (inZ && !st.InZone && HeadingOk(spec))
                    {
                        Exp(spec.Type).Tested++;   // a signalled crossing driven through
                        if (light == SignalLight.Red || light == SignalLight.RedYellow) AddFault(spec.Id, spec.FactId, spec.Severity, (int)light);
                        else if (light == SignalLight.Yellow && st.CouldStop) AddFault(spec.Id, spec.FactId, spec.YellowSeverity, (int)light);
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
                        // A test only if someone was on the crossing or within a few metres of it.
                        for (int i = 0; i < Pedestrians.Length; i++)
                            if (!Pedestrians[i].OnPavement && walk.DistanceTo(Pedestrians[i].Pos) < 6) { Exp(spec.Type).Tested++; break; }
                        for (int i = 0; i < Pedestrians.Length; i++)
                            if (Pedestrians[i].Active && walk.Contains(Pedestrians[i].Pos) && !JustBrakedForSomeone) { AddFault(spec.Id, spec.FactId, spec.Severity); break; }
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
                    // ... nor in the few metres after a junction, where a turn ends: a car rounding a corner settles
                    // into its lane there (Kirill, 2026-12-11: turning, he crossed into the other lane to get into his).
                    bool nearJunction = false;
                    if (count == 1) foreach (var cw in Track.Carriageways) if (cw != on && cw.Near(mid, KeepRightJunctionGraceM)) nearJunction = true;
                    if (count == 1 && !nearJunction && on.Centre != CentreLine.None)
                    {
                        double along = h.X * tan.X + h.Y * tan.Y;
                        if (Math.Abs(along) > 0.7)
                        {
                            if (Math.Abs(Ego.Speed) > 5 / 3.6) Exp(spec.Type).Seconds += Dt;
                            double side = along > 0 ? left : -left;   // positive = left of the middle, the way the car is going
                            wrong = side > KeepRightSlackM; right = side < 0;
                        }
                    }
                    if (wrong) { st.Over += Dt; if (st.Over >= 1.0 && !st.Faulted) { st.Faulted = true; if (!LaneCharged) { AddFault(spec.Id, spec.FactId, spec.Severity); keepFaultAt = Time; } } }
                    else { st.Over = 0; if (right) st.Faulted = false; }
                }
                else if (spec.Type == "must_stop")
                {
                    // Stopplikt: the wheels must stop inside the zone before the line. Leaving the zone without having
                    // stopped is the fault, whichever way the driver then goes.
                    bool inZ = Track.Zones[spec.Zone].Contains(Ego.Pos);
                    if (inZ && !st.InZone) st.MinV = double.MaxValue;
                    if (inZ) st.MinV = Math.Min(st.MinV, Math.Abs(Ego.Speed));
                    if (inZ && Math.Abs(Ego.Speed) <= StopSpeed) st.Stopped = true;
                    if (!inZ && st.InZone) Exp(spec.Type).Tested++;   // a stop line passed, stopped or not
                    if (!inZ && st.InZone && !st.Stopped) AddFault(spec.Id, spec.FactId, spec.Severity, st.MinV * 3.6);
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
                    if (headway < 2 * spec.MinS) Exp(spec.Type).Seconds += Dt;   // close enough behind someone that the gap mattered
                    if (headway < spec.MinS) st.Over += Dt; else st.Over = 0;
                    if (st.Over >= 1.0 && Time - st.LastFault >= 5.0) { st.LastFault = Time; if (!JustBrakedForCar) AddFault(spec.Id, spec.FactId, spec.Severity, headway); }
                }
            }
            if (underLimit) Exp("max_speed").Seconds += Dt;
            JudgeSight();
        }

        // The ego enters the yield zone: is a road user on `to_lane` closer to the conflict point than min_gap_s?
        void CheckYield(RuleSpec spec)
        {
            Vec2 cp = Track.ConflictPoints[spec.ConflictPoint];
            bool traffic = false;   // a test only if someone it had to give way to was coming within 8 s
            for (int i = 0; i < Npcs.Length; i++)
            {
                // Road users on to_lane, and any whose lane starts as to_lane and still goes through the conflict
                // point - a westbound car that will turn later is westbound traffic until it does.
                string own = this.spec[i].Lane;   // the way it drives now
                if (!Npcs[i].Active || Npcs[i].Speed < 0.1) continue;
                if (!SameTrafficAt(own, spec.ToLane, cp)) continue;   // turns off before, or another street's traffic
                var lane = Track.Lanes[own];
                double sCp = lane.ProjectS(cp);
                double ahead = sCp - Npcs[i].S;
                if (lane.IsRing) { double L = lane.Length; ahead = ((ahead % L) + L) % L; }
                if (ahead < 0) continue;                                        // already past the conflict point
                if (ahead / Npcs[i].Speed < 8) traffic = true;
                if (ahead / Npcs[i].Speed < spec.MinGapS) { Exp(spec.Type).Tested++; AddFault(spec.Id, spec.FactId, spec.Severity, ahead / Npcs[i].Speed); return; }
            }
            if (traffic) Exp(spec.Type).Tested++;
        }

        void Metrics(VehicleInput input)
        {
            double a = Ego.Accel;
            if (a > 0) SumPosAccelSq += a * a;
            if (started) { double j = (a - prevAccel) / Dt; SumJerkSq += j * j; }
            started = true; prevAccel = a;
            if (a < -4.5) { if (!hardBraking[0]) { hardBraking[0] = true; if (Braking == BrakeReason.None) HarshBrakes++; } }   // the instructor's is not the learner's
            else if (a > -3.5) hardBraking[0] = false;
            int sign = input.Steer > 0.1 ? 1 : (input.Steer < -0.1 ? -1 : 0);
            if (sign != 0) { if (lastSteerSign != 0 && sign != lastSteerSign) SteerReversals++; lastSteerSign = sign; }
        }
    }
}
