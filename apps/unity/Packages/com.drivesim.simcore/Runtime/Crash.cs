// A crash is a hit, not only lost points (Kirill, 2026-12-24: "it should be like an actual hit"). Cars are boxes with a
// weight. When the learner's car meets another car, a house, a tree or a post, both get the push that their speed, angle
// and weight give: a stop, a shove, a turn. Their tyres then bring them to rest. Sober on purpose: nothing leaves the
// ground, and nothing slides into people.
//
// A light touch (parking, a queue) costs its points and the drive goes on. After a hard one the instructor stops the
// car, no rule is judged any more, and the lesson ends when everything has come to rest (LessonRun).
//
// Off until EnableCrashes(), so older runs replay bit for bit. Deterministic, as everything here.
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    public struct Crash
    {
        public double T;
        /// <summary>How hard: the speed the two met at, across the place they touched, with a share of any scraping along it.</summary>
        public double ImpactKmh;
        /// <summary>A real crash, not a touch: the drive ends.</summary>
        public bool Hard;
        /// <summary>The other car, as an index in Npcs; -1 for a house, a tree or a post.</summary>
        public int Npc;
        public Vec2 At;
        /// <summary>The change of the learner's own velocity, m/s, for whoever draws the jolt.</summary>
        public Vec2 Push;
        /// <summary>The other car ran into the back of the learner, or into the learner standing still: no points.</summary>
        public bool NotTheirs;
    }

    public sealed partial class Simulation
    {
        /// <summary>Meeting something faster than this is a hard crash.</summary>
        public const double HardCrashKmh = 10;
        // Below this they lean on each other; it is no crash.
        const double TouchMps = 0.3;
        const double SpringMps = 2.0;   // slower than this they do not spring apart, or a car pressed to a wall would keep knocking on it
        const double ScrapeShare = 0.3, BodyFriction = 0.45, Bounce = 0.2;
        const double CarMass = 1400, MiddleM = (CarFrontM - CarRearM) / 2;
        const double LockedShare = 0.7, SpinStop = 5.0;   // locked wheels, share of the grip; tyres against a turn, rad/s² on dry road
        const double SameCrashS = 2.0;                    // touching again this soon is the same crash
        const double LightWaitS = 3.0, HardWaitS = 8.0, WreckWaitS = 20.0, WreckAwayM = 80.0;

        public bool CrashesOn { get; private set; }
        public readonly List<Crash> Crashes = new List<Crash>();
        /// <summary>There has been a hard crash: the instructor holds the brake and nothing more is judged.</summary>
        public bool HardCrash { get { return hardAt >= 0; } }
        /// <summary>...and everything has come to rest: time to end the drive.</summary>
        public bool HardCrashOver
        {
            get
            {
                if (hardAt < 0 || Time - hardAt < 1.6) return false;
                if (Time - hardAt >= 4) return true;
                if (sliding || Math.Abs(Ego.Speed) > StopSpeed) return false;
                if (loose != null) foreach (var l in loose) if (l.Mode == LooseMode.Sliding && l.Still <= 0) return false;
                return true;
            }
        }

        enum LooseMode { None, Sliding, Rejoining, Gone }
        /// <summary>A car knocked off its way. At is the middle of its body.</summary>
        struct LooseCar
        {
            public LooseMode Mode; public Vec2 At, Vel; public double Turn, Spin, Still; public bool Hard;
            public double Along, Left, Skew, Driven, Over;   // rejoining: how far off its way it stood, and over how many metres it comes back
        }
        LooseCar[] loose; bool[] npcOwn;   // npcOwn: a "fixed" car that was hit drives like a careful one from then on
        bool sliding; double side, spin, hardAt = -1, touchedAt = -1e9, stoodSince = -1;

        /// <summary>Make every car solid. Call once, before the first Step. Mixed into StateHash, so a replay without it shows
        /// up as a different hash.</summary>
        public void EnableCrashes()
        {
            if (Tick != 0) throw new InvalidOperationException("EnableCrashes must be called before the first step");
            if (CrashesOn) return;
            CrashesOn = true; Mix(0.81);
        }

        // ---- two boxes that meet

        struct Rigid
        {
            public Vec2 At, Vel; public double Turn, Spin, HalfL, HalfW, InvMass, InvInertia;
            public Vec2 Ahead { get { return new Vec2(Math.Cos(Turn), Math.Sin(Turn)); } }
            public Vec2 VelAt(Vec2 p) { return new Vec2(Vel.X - Spin * (p.Y - At.Y), Vel.Y + Spin * (p.X - At.X)); }
            public void Weigh(double mass) { InvMass = 1 / mass; InvInertia = 3 / (mass * (HalfL * HalfL + HalfW * HalfW)); }
            public void Push(Vec2 impulse, Vec2 p)
            {
                Vel = Vel + impulse * InvMass; Vec2 r = p - At; Spin += (r.X * impulse.Y - r.Y * impulse.X) * InvInertia;
            }
        }

        static double MassOf(NpcSpec n) { return n.Kind == "van" ? 2200 : n.Kind == "lorry" ? 9000 : n.Kind == "bus" || n.LengthM > 6 ? 11000 : CarMass; }
        static double HalfWidthOf(NpcSpec n) { return n.LengthM > 6 || n.Kind == "lorry" || n.Kind == "bus" ? 1.25 : n.Kind == "van" ? 1.0 : CarHalfWidth; }

        /// <summary>Do they overlap? n points from a to b, at is the middle of the part they share, depth how far they are in.</summary>
        static bool Meet(Rigid a, Rigid b, out Vec2 n, out Vec2 at, out double depth)
        {
            n = at = default(Vec2); depth = 0;
            Vec2 ha = a.Ahead, hb = b.Ahead, d = b.At - a.At; double soonest = double.MaxValue, least = double.MaxValue; bool timed = false;
            var axes = new[] { ha, new Vec2(-ha.Y, ha.X), hb, new Vec2(-hb.Y, hb.X) };
            foreach (var axis in axes)
            {
                Vec2 ax = Dot(d, axis) < 0 ? axis * -1 : axis;
                double over = Reach(a, ax) + Reach(b, ax) - Dot(d, ax);
                if (over <= 0) return false;
                // The side they came in through is the one they crossed last: overlap over closing speed. The shallowest side
                // when they are not closing.
                double closing = Dot(a.Vel - b.Vel, ax);
                if (closing > 0.05) { double t = over / closing; if (!timed || t < soonest) { timed = true; soonest = t; n = ax; depth = over; } }
                else if (!timed && over < least) { least = over; n = ax; depth = over; }
            }
            at = Shared(a, b); return true;
        }

        static double Reach(Rigid r, Vec2 ax) { Vec2 h = r.Ahead; return r.HalfL * Math.Abs(Dot(h, ax)) + r.HalfW * Math.Abs(Dot(new Vec2(-h.Y, h.X), ax)); }

        static Vec2 Corner(Rigid r, int k)
        {
            Vec2 h = r.Ahead, n = new Vec2(-h.Y, h.X);
            return r.At + h * (k == 0 || k == 3 ? r.HalfL : -r.HalfL) + n * (k < 2 ? r.HalfW : -r.HalfW);
        }

        /// <summary>The middle of the part both boxes cover: a, cut by each side of b.</summary>
        static Vec2 Shared(Rigid a, Rigid b)
        {
            var shape = new List<Vec2>(8); for (int k = 0; k < 4; k++) shape.Add(Corner(a, k));
            Vec2 hb = b.Ahead, nb = new Vec2(-hb.Y, hb.X);
            for (int s = 0; s < 4 && shape.Count > 0; s++)
            {
                Vec2 ax = s == 0 ? hb : s == 1 ? hb * -1 : s == 2 ? nb : nb * -1; double most = Dot(b.At, ax) + (s < 2 ? b.HalfL : b.HalfW);
                var cut = new List<Vec2>(8);
                for (int k = 0; k < shape.Count; k++)
                {
                    Vec2 p = shape[k], q = shape[(k + 1) % shape.Count]; double dp = Dot(p, ax) - most, dq = Dot(q, ax) - most;
                    if (dp <= 0) cut.Add(p);
                    if (dp * dq < 0) cut.Add(p + (q - p) * (dp / (dp - dq)));
                }
                shape = cut;
            }
            if (shape.Count == 0) return (a.At + b.At) * 0.5;
            Vec2 sum = new Vec2(0, 0); foreach (var p in shape) sum = sum + p;
            return sum * (1.0 / shape.Count);
        }

        /// <summary>The push between them. Gives the speed they met at, straight into each other and with a share of the scraping.</summary>
        static double Strike(ref Rigid a, ref Rigid b, Vec2 n, Vec2 at, out double closing)
        {
            Vec2 rel = a.VelAt(at) - b.VelAt(at); closing = Dot(rel, n);
            if (closing <= 0) return 0;
            Vec2 t = new Vec2(-n.Y, n.X); double slip = Dot(rel, t);
            double e = closing > SpringMps ? Bounce : 0;
            double j = (1 + e) * closing / Give(a, b, n, at);
            double jt = Math.Min(BodyFriction * j, Math.Abs(slip) / Give(a, b, t, at)) * Math.Sign(slip);
            Vec2 push = n * j + t * jt;
            a.Push(push * -1, at); b.Push(push, at);
            return Math.Sqrt(closing * closing + ScrapeShare * ScrapeShare * slip * slip);
        }

        /// <summary>How easily the two give way to each other along ax at that point.</summary>
        static double Give(Rigid a, Rigid b, Vec2 ax, Vec2 at)
        {
            Vec2 ra = at - a.At, rb = at - b.At; double ca = ra.X * ax.Y - ra.Y * ax.X, cb = rb.X * ax.Y - rb.Y * ax.X;
            return a.InvMass + b.InvMass + ca * ca * a.InvInertia + cb * cb * b.InvInertia;
        }

        /// <summary>Metres the learner's car is inside NPC i's body; 0 when they do not overlap.</summary>
        public double DepthIn(int i) { Vec2 n, at; double d; return Npcs[i].Active && Meet(EgoBody(), NpcBody(i), out n, out at, out d) ? d : 0; }

        // ---- the learner's car

        Rigid EgoBody()
        {
            Vec2 h = new Vec2(Math.Cos(Ego.Heading), Math.Sin(Ego.Heading));
            double turning = sliding ? spin : Ego.Speed / Params.WheelBase * Math.Tan(Ego.SteerAngle), across = sliding ? side : turning * MiddleM;
            var r = new Rigid { At = Ego.Pos + h * MiddleM, Turn = Ego.Heading, Vel = h * Ego.Speed + new Vec2(-h.Y, h.X) * across, Spin = turning, HalfL = (CarFrontM + CarRearM) / 2, HalfW = CarHalfWidth };
            r.Weigh(CarMass); return r;
        }

        void SetEgo(Rigid r)
        {
            Vec2 h = r.Ahead;
            Ego.Pos = r.At - h * MiddleM; Ego.Heading = r.Turn; Ego.Speed = Dot(r.Vel, h);
            side = Dot(r.Vel, new Vec2(-h.Y, h.X)); spin = r.Spin;
            double rolling = Ego.Speed / Params.WheelBase * Math.Tan(Ego.SteerAngle);
            sliding = Math.Abs(side - spin * MiddleM) > 0.15 || Math.Abs(spin - rolling) > 0.15;
        }

        /// <summary>One step of the learner's car knocked sideways: the tyres bring it straight again, the brake works, the wheel
        /// and the throttle do not until it rolls the way it points.</summary>
        void SlideEgo(VehicleInput input)
        {
            var r = EgoBody(); double grip = Track.Friction * Params.Gravity; var was = Ego;
            r.Spin = Toward0(r.Spin, SpinStop * Track.Friction * Dt); r.Turn += r.Spin * Dt;
            Vec2 h = r.Ahead, n = new Vec2(-h.Y, h.X);
            double along = Toward0(Dot(r.Vel, h), (Params.RollingDecel + input.Brake * LockedShare * grip) * Dt), across = Toward0(Dot(r.Vel, n), 0.8 * grip * Dt);
            r.Vel = h * along + n * across; r.At = r.At + r.Vel * Dt;
            if (MeetsSomeone(r, r.Vel)) { r = EgoBody(); r.Vel = new Vec2(0, 0); r.Spin = 0; }
            SetEgo(r); Ego.Accel = (Ego.Speed - was.Speed) / Dt;
        }

        static double Toward0(double v, double by) { return Math.Abs(v) <= by ? 0 : v - Math.Sign(v) * by; }

        /// <summary>A knocked car stops short of people. The game shows nobody hurt.</summary>
        bool MeetsSomeone(Rigid r, Vec2 vel)
        {
            if (vel.Length < 0.05 && Math.Abs(r.Spin) < 0.05) return false;
            Vec2 h = r.Ahead, n = new Vec2(-h.Y, h.X);
            foreach (var list in new[] { NearbyWalkers, OtherPeople })
                foreach (int i in list)
                {
                    Vec2 d = Pedestrians[i].Pos - r.At; if (d.Length > r.HalfL + 3) continue;
                    double u = Math.Max(0, Math.Abs(Dot(d, h)) - r.HalfL), v = Math.Max(0, Math.Abs(Dot(d, n)) - r.HalfW);
                    if (u * u + v * v < 0.35 * 0.35) return true;
                }
            return false;
        }

        // ---- something solid: a body nothing moves

        static Rigid BodyOf(Obstacle o, Vec2 from)
        {
            if (o.IsBox) return new Rigid { At = o.Center, Turn = Math.Atan2(o.Axis.Y, o.Axis.X), HalfL = o.HalfLength, HalfW = o.HalfWidth };
            // A trunk or a post: a square of its size, turned towards the nearest part of the car.
            Vec2 d = o.Center - from; return new Rigid { At = o.Center, Turn = Math.Atan2(d.Y, d.X), HalfL = o.Radius, HalfW = o.Radius };
        }

        static Vec2 Nearest(Rigid r, Vec2 p)
        {
            Vec2 h = r.Ahead, n = new Vec2(-h.Y, h.X), d = p - r.At;
            return r.At + h * Math.Max(-r.HalfL, Math.Min(r.HalfL, Dot(d, h))) + n * Math.Max(-r.HalfW, Math.Min(r.HalfW, Dot(d, n)));
        }

        static bool MeetSolid(Rigid r, Obstacle o, out Vec2 n, out Vec2 at, out double depth)
        {
            if (!o.IsBox)
            {
                at = Nearest(r, o.Center); Vec2 d = o.Center - at; double l = d.Length; depth = o.Radius - l; n = l > 1e-6 ? d * (1 / l) : r.Ahead;
                if (l > 1e-6) return depth > 0;   // its middle is still outside the car
            }
            return Meet(r, BodyOf(o, r.At), out n, out at, out depth);
        }

        readonly List<int> solidNear = new List<int>();
        void SolidsNear(Rigid r)
        {
            solidNear.Clear(); if (obstacles == null) return;
            double reach = Math.Sqrt(r.HalfL * r.HalfL + r.HalfW * r.HalfW);
            int x0 = (int)Math.Floor((r.At.X - reach) / ObstacleCell), x1 = (int)Math.Floor((r.At.X + reach) / ObstacleCell), y0 = (int)Math.Floor((r.At.Y - reach) / ObstacleCell), y1 = (int)Math.Floor((r.At.Y + reach) / ObstacleCell);
            for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++)
            {
                List<int> l; if (!obstacleCells.TryGetValue(((long)x << 32) ^ (uint)y, out l)) continue;
                foreach (int i in l) if (!solidNear.Contains(i) && Vec2.Distance(obstacles[i].Center, r.At) <= obstacles[i].Radius + reach) solidNear.Add(i);
            }
        }

        /// <summary>The learner's car against what stands beside the road.</summary>
        void HitSolids(VehicleState before)
        {
            if (obstacles == null || !Overlaps(Ego, 0) || Overlaps(before, 0)) return;   // one that started inside may drive out
            double kmh = Math.Abs(before.Speed) * 3.6;
            for (int pass = 0; pass < 3; pass++)
            {
                var r = EgoBody(); SolidsNear(r); bool any = false;
                foreach (int i in solidNear)
                {
                    Vec2 n, at; double depth; if (!MeetSolid(r, obstacles[i], out n, out at, out depth)) continue;
                    any = true; Vec2 v = r.Vel; double closing; var wall = BodyOf(obstacles[i], r.At);
                    double hit = Strike(ref r, ref wall, n, at, out closing);
                    r.At = r.At - n * (depth + 1e-4);
                    Register(-1, closing, hit, at, r.Vel - v, kmh, false);
                }
                if (!any) break;
                SetEgo(r);
            }
            // Wedged between two of them: it stays where it was.
            if (Overlaps(Ego, 0)) { Ego = new VehicleState { Pos = before.Pos, Heading = before.Heading, SteerAngle = Ego.SteerAngle }; sliding = false; side = spin = 0; }
        }

        /// <summary>Write the crash down, once; points once per crash however many things it takes in.</summary>
        void Register(int npc, double closing, double hit, Vec2 at, Vec2 push, double egoKmh, bool notTheirs)
        {
            bool same = Time - touchedAt < SameCrashS; touchedAt = Time;
            if (closing <= TouchMps) return;
            double kmh = hit * 3.6; bool hard = kmh >= HardCrashKmh;
            // Scraping along something is one noise, not one per step.
            if (Crashes.Count > 0 && Time - Crashes[Crashes.Count - 1].T < 0.5 && kmh <= Crashes[Crashes.Count - 1].ImpactKmh) return;
            Crashes.Add(new Crash { T = Time, ImpactKmh = kmh, Hard = hard, Npc = npc, At = at, Push = push, NotTheirs = notTheirs });
            if (notTheirs || HardCrash) return;
            if (hard) hardAt = Time;
            if (!same) { Collisions++; AddFault("collision", null, Severity.Critical, double.NaN, egoKmh); }
        }

        // ---- the other cars

        /// <summary>The body of NPC i, as the view draws it: on its way with its rear wheels rolling, or where a crash left it.</summary>
        Rigid NpcBody(int i)
        {
            var n = spec[i]; double mid = CarFrontM - n.LengthM / 2;
            Rigid r = new Rigid { HalfL = n.LengthM / 2, HalfW = HalfWidthOf(n) };
            if (Npcs[i].Loose)
            {
                r.Turn = Npcs[i].Heading; r.At = Npcs[i].Pos + r.Ahead * mid; r.Vel = r.Ahead * Npcs[i].Speed;
                if (loose[i].Mode == LooseMode.Sliding) { r.Vel = loose[i].Vel; r.Spin = loose[i].Spin; }
            }
            else
            {
                var pose = WayPose(i, Npcs[i].S); r.Turn = pose.Heading; r.At = pose.Mid; r.Vel = r.Ahead * Npcs[i].Speed; r.Spin = pose.Curvature * Npcs[i].Speed;
            }
            r.Weigh(MassOf(n)); return r;
        }

        RollingPose WayPose(int i, double s)
        {
            var n = spec[i]; var p = new RollingPose();
            p.Follow(Track.Lanes[n.Lane], s + CarFrontM - n.LengthM / 2, n.LengthM > 6 ? n.LengthM * 0.28 : 1.35, true); return p;
        }

        void KnockLoose(int i, Rigid r, bool hard)
        {
            if (loose == null) { loose = new LooseCar[Npcs.Length]; npcOwn = new bool[Npcs.Length]; }
            hard |= loose[i].Mode == LooseMode.Sliding && loose[i].Hard;
            loose[i] = new LooseCar { Mode = LooseMode.Sliding, At = r.At, Vel = r.Vel, Turn = r.Turn, Spin = r.Spin, Hard = hard };
            npcOwn[i] = true; ShowLoose(i, r.Vel.Length);
        }

        void ShowLoose(int i, double speed)
        {
            var n = spec[i]; var l = loose[i]; var lane = Track.Lanes[n.Lane];
            Vec2 h = new Vec2(Math.Cos(l.Turn), Math.Sin(l.Turn)), root = l.At - h * (CarFrontM - n.LengthM / 2);
            double s = lane.ProjectS(root, Npcs[i].S - 15, Npcs[i].S + 15);
            npcS[i] = s; npcV[i] = 0; npcPull[i] = 0; npcTarget[i] = double.NaN; npcBlocked[i] = true;   // it is not about to arrive anywhere
            Npcs[i] = new NpcState { Id = n.Id, Active = true, S = s, Speed = speed, Pos = root, Heading = l.Turn, Loose = true };
        }

        /// <summary>One step of a car that has been hit. True when that was all there is to do for it.</summary>
        bool UpdateLoose(int i)
        {
            if (loose == null || loose[i].Mode == LooseMode.None) return false;
            var l = loose[i]; var n = spec[i];
            if (l.Mode == LooseMode.Gone) { Npcs[i] = new NpcState { Id = n.Id, Active = false, S = Npcs[i].S, Pos = Npcs[i].Pos }; return true; }
            if (l.Mode == LooseMode.Rejoining) { Rejoin(i); return true; }
            double grip = Track.Friction * Params.Gravity, v = l.Vel.Length;
            if (v > 0.05 || Math.Abs(l.Spin) > 0.05)
            {
                l.Vel = v > 1e-9 ? l.Vel * (Toward0(v, LockedShare * grip * Dt) / v) : l.Vel;
                l.Spin = Toward0(l.Spin, SpinStop * Track.Friction * Dt);
                Vec2 at = l.At; double turn = l.Turn; l.At = l.At + l.Vel * Dt; l.Turn += l.Spin * Dt; l.Still = 0;
                loose[i] = l; ShowLoose(i, l.Vel.Length);
                var r = NpcBody(i);
                if (MeetsSomeone(r, r.Vel)) { l.At = at; l.Turn = turn; l.Vel = new Vec2(0, 0); l.Spin = 0; loose[i] = l; ShowLoose(i, 0); return true; }
                SolidsNear(r); bool hitAny = false;
                foreach (int o in solidNear)
                {
                    Vec2 nn, p; double depth, closing; if (!MeetSolid(r, obstacles[o], out nn, out p, out depth)) continue;
                    var wall = BodyOf(obstacles[o], r.At); Strike(ref r, ref wall, nn, p, out closing); r.At = r.At - nn * depth; hitAny = true;
                }
                if (hitAny) KnockLoose(i, r, l.Hard);
                HitTheNext(i);
                return true;
            }
            l.Vel = new Vec2(0, 0); l.Spin = 0; l.Still += Dt; loose[i] = l; ShowLoose(i, 0);
            if (l.Still < (l.Hard ? HardWaitS : LightWaitS)) return true;
            var way = WayPose(i, npcS[i]); Vec2 h = new Vec2(Math.Cos(way.Heading), Math.Sin(way.Heading)), d = l.At - way.Mid;
            l.Along = Dot(d, h); l.Left = Dot(d, new Vec2(-h.Y, h.X)); l.Skew = Math.IEEERemainder(l.Turn - way.Heading, 2 * Math.PI);
            if (Math.Abs(l.Skew) < 0.6 && Math.Abs(l.Left) < 2 && Math.Abs(l.Along) < 2)
            {
                l.Mode = LooseMode.Rejoining; l.Driven = 0; l.Over = 8 + 5 * Math.Abs(l.Left) + 8 * Math.Abs(l.Skew); loose[i] = l; npcBlocked[i] = false;
            }
            else if (l.Still > WreckWaitS && Vec2.Distance(l.At, Ego.Pos) > WreckAwayM)
            {
                // Too far round to drive on. Towed away once the learner has left, or its street would stay blocked for good.
                TowAway(i);
            }
            return true;
        }

        void TowAway(int i)
        {
            if (spec[i].RespawnS > 0) { loose[i].Mode = LooseMode.None; if (npcIn == null) return; npcIn[i] = false; npcGoneAt[i] = Time; }
            else loose[i].Mode = LooseMode.Gone;
            var n = Npcs[i]; Npcs[i] = new NpcState { Id = n.Id, Active = false, S = n.S, Pos = n.Pos };
        }

        /// <summary>Driving on after a touch: an ordinary careful driver, drawn a little beside its way until it is back on it.</summary>
        void Rejoin(int i)
        {
            var n = spec[i]; double s0 = npcS[i];
            UpdateCareful(i, n, Track.Lanes[n.Lane]);
            if (!Npcs[i].Active) { loose[i].Mode = LooseMode.None; return; }
            var l = loose[i]; double ds = npcS[i] - s0; if (ds < 0) ds += Track.Lanes[n.Lane].Length; l.Driven += ds;
            double u = l.Driven / l.Over; if (u >= 1) { loose[i].Mode = LooseMode.None; return; }
            double k = 1 - u * u * (3 - 2 * u), slope = -6 * u * (1 - u) / l.Over;
            var way = WayPose(i, npcS[i]); Vec2 h = new Vec2(Math.Cos(way.Heading), Math.Sin(way.Heading));
            l.At = way.Mid + h * (l.Along * k) + new Vec2(-h.Y, h.X) * (l.Left * k); l.Turn = way.Heading + l.Skew * k + Math.Atan(l.Left * slope);
            loose[i] = l;
            var s = Npcs[i]; s.Loose = true; s.Heading = l.Turn; s.Pos = l.At - new Vec2(Math.Cos(l.Turn), Math.Sin(l.Turn)) * (CarFrontM - n.LengthM / 2); Npcs[i] = s;
        }

        /// <summary>A knocked car runs into the next one.</summary>
        void HitTheNext(int i)
        {
            foreach (int k in Near(Npcs[i].Pos, 24).ToArray())
            {
                if (k == i || !Npcs[k].Active) continue;
                var a = NpcBody(i); var b = NpcBody(k); if (Vec2.Distance(a.At, b.At) > a.HalfL + a.HalfW + b.HalfL + b.HalfW) continue;
                Vec2 n, at; double depth, closing; if (!Meet(a, b, out n, out at, out depth)) continue;
                double hit = Strike(ref a, ref b, n, at, out closing); a.At = a.At - n * depth;
                KnockLoose(i, a, hit * 3.6 >= HardCrashKmh);
                if (closing > TouchMps) KnockLoose(k, b, hit * 3.6 >= HardCrashKmh);
            }
        }

        readonly List<int> bodiesNear = new List<int>();
        /// <summary>The learner's car against the other cars.</summary>
        void HitCars(VehicleState before)
        {
            if (Math.Abs(Ego.Speed) > StopSpeed || sliding) stoodSince = -1; else if (stoodSince < 0) stoodSince = Time;
            bodiesNear.Clear(); bodiesNear.AddRange(Near(Ego.Pos, 16));
            foreach (int i in bodiesNear)
            {
                if (!Npcs[i].Active || Vec2.Distance(Npcs[i].Pos, Ego.Pos) > spec[i].LengthM + 5) continue;
                var a = EgoBody(); var b = NpcBody(i); if (Vec2.Distance(a.At, b.At) > a.HalfL + a.HalfW + b.HalfL + b.HalfW) continue;
                Vec2 n, at; double depth; if (!Meet(a, b, out n, out at, out depth)) continue;
                Vec2 rel = a.VelAt(at) - b.VelAt(at); double met = Dot(rel, n), mine = Math.Max(0, Dot(a.VelAt(at), n)), theirs = Math.Max(0, -Dot(b.VelAt(at), n));
                double kmh = Math.Abs(before.Speed) * 3.6;
                if (met <= TouchMps)
                {
                    // Leaning on each other: whoever pushes gets no further, the other one does not move.
                    touchedAt = Time;
                    if (theirs > mine && (loose == null || loose[i].Mode != LooseMode.Sliding)) { b.At = b.At + n * (depth + 1e-4); b.Vel = new Vec2(0, 0); b.Spin = 0; KnockLoose(i, b, false); }
                    else
                    {
                        b.InvMass = b.InvInertia = 0; double c; Strike(ref a, ref b, n, at, out c);
                        a.At = a.At - n * (depth + 1e-4); SetEgo(a);
                    }
                }
                else
                {
                    bool behind = Dot(n, a.Ahead) < -0.8 && Ego.Speed >= 0;   // the hit comes from straight behind
                    bool notTheirs = theirs > mine && (behind || (stoodSince >= 0 && Time - stoodSince >= SameCrashS));
                    Vec2 v = a.Vel; double c, hit = Strike(ref a, ref b, n, at, out c), share = mine + theirs > 1e-9 ? mine / (mine + theirs) : 1;
                    a.At = a.At - n * ((depth + 1e-4) * share); b.At = b.At + n * ((depth + 1e-4) * (1 - share));
                    SetEgo(a); KnockLoose(i, b, hit * 3.6 >= HardCrashKmh);
                    Register(i, c, hit, at, a.Vel - v, kmh, notTheirs);
                }
                // Not pushed into a house by it.
                if (obstacles != null && Overlaps(Ego, 0) && !Overlaps(before, 0)) { Ego.Pos = before.Pos; Ego.Heading = before.Heading; }
            }
        }

        /// <summary>Where a car that has been hit stands across this lane ahead of s: the nearest part of it, or +inf.</summary>
        double LooseAhead(int k, Lane lane, double s)
        {
            double best = double.PositiveInfinity; var r = NpcBody(k);
            for (int c = 0; c < 5; c++)
            {
                Vec2 p = c < 4 ? Corner(r, c) : r.At; double q = lane.ProjectS(p, s - 15, s + 95);
                if (q > s && Vec2.Distance(lane.PointAt(q), p) < 1.4) best = Math.Min(best, q);
            }
            return best;
        }
    }
}
