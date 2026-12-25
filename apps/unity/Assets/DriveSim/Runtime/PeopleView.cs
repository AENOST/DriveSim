// Puts the simulation's people on screen. A town has two or three thousand of them; only the nearest few dozen have a
// body, taken from a small stock and given back when they are out of sight, so the cost is the same however big the
// town is. Somebody using a crossing always comes before somebody on the pavement: the learner has to see them.
//
// On the pavement people keep out of each other's way and round trees, lamp posts, benches and parked bikes. That moves
// only the drawing, by at most 65 cm, and never anybody who is crossing or about to: there the picture is exactly what
// is judged.
using System.Collections.Generic;
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class PeopleView
    {
        // Bodies at once, and how far off people on the pavement are drawn. Not yet measured on a phone.
        const int Most = 90, MostPhone = 34;
        const float FarM = 170f, FarPhoneM = 95f, TurnDegS = 260f, AsideMS = 0.9f, AsideMS2 = 5f, MostAside = 0.65f, ByWall = 0.1f;
        const float TwinsM = 30f, ChangeM = 70f;
        const int NewPerFrame = 3;

        sealed class Person
        {
            public int I, Look, Seen; public PedestrianFigure Fig; public Vector3 Pos; public float Yaw, Aside, AsideV, Y, Score, Due;
            public Vector2 Ahead, Going, Slip; public float Room, WallOn; public bool Fresh, Unposed; public string Group;
        }
        struct Candidate { public int I; public float Score; }

        readonly Track track; readonly Transform parent;
        readonly Vec2[] prev; readonly bool[] onPath;   // onPath: prev holds this person's last step
        readonly Dictionary<int, Person> shown = new Dictionary<int, Person>();
        readonly List<Person> list = new List<Person>();
        readonly List<Candidate> wanted = new List<Candidate>();
        readonly Dictionary<int, Stack<PedestrianFigure>> stock = new Dictionary<int, Stack<PedestrianFigure>>();
        readonly Dictionary<long, List<Obstacle>> posts = new Dictionary<long, List<Obstacle>>();
        static readonly System.Comparison<Candidate> NearestFirst = (a, b) => a.Score.CompareTo(b.Score);
        static readonly System.Comparison<Person> NearestPerson = (a, b) => a.Score.CompareTo(b.Score);
        int frame, round;
        // For the one person being placed: what is in the way across their path, metres to their left, and how close they may come.
        struct InTheWay { public float At, Room, Weight; public bool Beside; }
        readonly List<InTheWay> way = new List<InTheWay>(); bool mustGiveWay;
        readonly Dictionary<WalkLoop, float> wallOn = new Dictionary<WalkLoop, float>();

        public PeopleView(Track track, Transform parent, IList<Obstacle> solids)
        {
            this.track = track; this.parent = parent;
            prev = new Vec2[track.Pedestrians.Count]; onPath = new bool[prev.Length];
            if (solids != null) foreach (var o in solids)
            {
                if (o.IsBox ? o.HalfWidth > 0.32 || o.HalfLength > 1.9 : o.Radius > 1.2) continue;   // houses, hedges: nobody walks into those
                long k = Key(o.Center.X, o.Center.Y); List<Obstacle> l;
                if (!posts.TryGetValue(k, out l)) posts[k] = l = new List<Obstacle>();
                l.Add(o);
            }
        }

        const double Cell = 4;
        static long Key(double x, double y) { return ((long)System.Math.Floor(x / Cell) << 32) ^ (uint)(int)System.Math.Floor(y / Cell); }

        public void Clear()
        {
            foreach (var p in list) if (p.Fig != null) Object.Destroy(p.Fig.gameObject);
            foreach (var s in stock.Values) foreach (var f in s) if (f != null) Object.Destroy(f.gameObject);
            list.Clear(); shown.Clear(); stock.Clear();
        }

        /// <summary>Before each step of the simulation: where everybody drawn is now, to draw the way between two steps.</summary>
        public void Remember(Simulation sim)
        {
            foreach (var p in list) { prev[p.I] = sim.Pedestrians[p.I].Pos; onPath[p.I] = true; }
        }

        public void Draw(Simulation sim, bool running, float k, Vector3 eye, float drawDistance)
        {
            bool phone = Application.isMobilePlatform;
            if (frame++ % 12 == 0 || !running) Choose(sim, eye, phone ? MostPhone : Most, Mathf.Min(drawDistance, phone ? FarPhoneM : FarM), drawDistance);
            Bodies();
            float dt = running ? Time.deltaTime : 0f;
            foreach (var p in list) if (p.Fig != null) Place(sim, p, running, k, dt);
            foreach (var p in list) if (p.Fig != null) Step(sim, p, eye, dt);
        }

        /// <summary>Who gets a body: the nearest, people on or at a crossing first. Those who have one keep it a little longer,
        /// so nobody blinks in and out at the edge.</summary>
        void Choose(Simulation sim, Vector3 eye, int most, float farM, float crossersM)
        {
            wanted.Clear();
            Consider(sim, sim.NearbyWalkers, eye, farM); Consider(sim, sim.OtherPeople, eye, crossersM);
            wanted.Sort(NearestFirst);
            round++;
            for (int n = 0; n < wanted.Count && n < most; n++)
            {
                Person p; int i = wanted[n].I;
                if (!shown.TryGetValue(i, out p))
                {
                    p = new Person { I = i, Look = LookFor(sim, i), Fresh = true, Group = track.Pedestrians[i].Group };
                    shown[i] = p; list.Add(p); onPath[i] = false;
                }
                p.Seen = round; p.Score = wanted[n].Score;
            }
            for (int n = list.Count - 1; n >= 0; n--)
            {
                var p = list[n]; if (p.Seen == round) continue;
                PutAway(p); shown.Remove(p.I); list.RemoveAt(n);
            }
            list.Sort(NearestPerson);   // the nearest are dressed first
            PartTwins(sim);
        }

        /// <summary>People move, so two who look the same can come close to each other later on. One of them is then dressed
        /// as somebody else, but only where nobody sees it happen: out of every camera's view, or far away.</summary>
        void PartTwins(Simulation sim)
        {
            for (int a = 0; a < list.Count; a++) for (int b = a + 1; b < list.Count; b++)
            {
                Person p = list[a], q = list[b];
                if (p.Look / 4 != q.Look / 4 || Vec2.Distance(sim.Pedestrians[p.I].Pos, sim.Pedestrians[q.I].Pos) > TwinsM * 0.6f) continue;
                Person who = Unseen(q) ? q : Unseen(p) ? p : null; if (who == null) continue;
                int look = LookFor(sim, who.I); if (look / 4 == who.Look / 4) continue;
                PutAway(who); who.Look = look;
                return;   // one at a time, this is looked at five times a second
            }
        }

        static bool Unseen(Person p) { return p.Fig == null || p.Score > ChangeM || !p.Fig.Seen; }

        void PutAway(Person p)
        {
            if (p.Fig == null) return;
            Stack<PedestrianFigure> s; if (!stock.TryGetValue(p.Look, out s)) stock[p.Look] = s = new Stack<PedestrianFigure>();
            p.Fig.gameObject.SetActive(false); s.Push(p.Fig); p.Fig = null;
        }

        /// <summary>Their own look, unless somebody close by is already the same person in the same or other clothes (the same
        /// clothes count double). When everybody is close by somewhere, the one who is furthest off.</summary>
        int LookFor(Simulation sim, int i)
        {
            string id = track.Pedestrians[i].Id; Vec2 at = sim.Pedestrians[i].Pos; int best = 0; double furthest = -1;
            if (track.Pedestrians[i].Child != null && !track.Pedestrians[i].Child.Adult) return PedestrianFigure.ChildLook(i);
            for (int n = 0; n < 12; n++)
            {
                int look = PedestrianFigure.LookOf(n == 0 ? id : id + "/" + n); double nearest = TwinsM;
                foreach (var q in list) if (q.I != i && q.Look / 4 == look / 4) nearest = System.Math.Min(nearest, Vec2.Distance(sim.Pedestrians[q.I].Pos, at) * (q.Look == look ? 0.5 : 1));
                if (nearest > furthest) { furthest = nearest; best = look; }
                if (nearest >= TwinsM) break;
            }
            return best;
        }

        void Consider(Simulation sim, IList<int> people, Vector3 eye, float farM)
        {
            for (int n = 0; n < people.Count; n++)
            {
                int i = people[n]; var st = sim.Pedestrians[i];
                float dx = (float)st.Pos.X - eye.x, dz = (float)st.Pos.Y - eye.z, d = Mathf.Sqrt(dx * dx + dz * dz); bool has = shown.ContainsKey(i);
                if (d > farM * (has ? 1.05f : 1f)) continue;
                bool crosser = track.Pedestrians[i].Loop == null;
                wanted.Add(new Candidate { I = i, Score = (crosser ? d * 0.25f : d) - (has ? 6f : 0f) });
            }
        }

        void Bodies()
        {
            int made = 0;
            foreach (var p in list)
            {
                if (p.Fig != null) continue;
                Stack<PedestrianFigure> s;
                if (stock.TryGetValue(p.Look, out s) && s.Count > 0) { p.Fig = s.Pop(); p.Fig.gameObject.SetActive(true); }
                else if (made < NewPerFrame || p.Score < 12f) { p.Fig = PedestrianFigure.Build(p.Look, parent); made++; }
                else continue;
                p.Fig.Become(track.Pedestrians[p.I].Id, p.Look); p.Unposed = true;
            }
        }

        void Place(Simulation sim, Person p, bool running, float k, float dt)
        {
            var st = sim.Pedestrians[p.I]; var spec = track.Pedestrians[p.I];
            bool between = running && onPath[p.I] && Vec2.Distance(prev[p.I], st.Pos) < 1.0;
            Vec2 at = between ? prev[p.I] + (st.Pos - prev[p.I]) * k : st.Pos;
            float yaw = 90f - (float)(st.Heading * Mathf.Rad2Deg);
            p.Yaw = p.Fresh ? yaw : Mathf.MoveTowardsAngle(p.Yaw, yaw, TurnDegS * dt);
            // Kerbs are 12 cm: up on the pavement, down on the road.
            float y = OnCrossing(st.Pos) || (spec.Child != null && Vec2.Distance(st.Pos, spec.A) > (spec.Child.Adult ? -StandingBuses.WaitsM : ChildrenNear.OutM)) ? 0f : 0.12f; p.Y = p.Fresh ? y : Mathf.MoveTowards(p.Y, y, 0.55f * dt);
            Vector3 was = p.Pos; p.Pos = new Vector3((float)at.X, p.Y, (float)at.Y);
            if (dt > 0f) p.Going = p.Fresh ? Vector2.zero : Vector2.ClampMagnitude(new Vector2(p.Pos.x - was.x, p.Pos.z - was.z) / dt, 2.5f);
            Vector2 ahead = new Vector2((float)System.Math.Cos(st.Heading), (float)System.Math.Sin(st.Heading));
            if (p.Fresh) p.Slip = Vector2.zero;
            else
            {
                // Aside is measured from the way they face. When they turn round or go round a corner they are still where
                // they were: what no longer fits in Aside goes into Slip, and they walk that off.
                float c = p.Ahead.x * ahead.x + p.Ahead.y * ahead.y;
                p.Slip += (new Vector2(-p.Ahead.y, p.Ahead.x) - new Vector2(-ahead.y, ahead.x) * c) * p.Aside;
                p.Aside *= c; p.AsideV *= c; p.Slip = Vector2.MoveTowards(p.Slip, Vector2.zero, 0.7f * dt);
            }
            p.Ahead = ahead;
            // Whoever crosses is where the simulation has them; on the way to the kerb people come back to their line.
            p.Room = st.Active || spec.Child != null ? 0f : spec.Loop != null || !ByCrossing(st.Pos) ? MostAside
                : MostAside * Mathf.Clamp01(((float)System.Math.Min(Vec2.Distance(st.Pos, spec.A), Vec2.Distance(st.Pos, spec.B)) - 0.5f) / 1.5f);
            p.WallOn = spec.Loop != null ? WallOn(spec.Loop) : 0f;
        }

        void Step(Simulation sim, Person p, Vector3 eye, float dt)
        {
            float d2 = (p.Pos.x - eye.x) * (p.Pos.x - eye.x) + (p.Pos.z - eye.z) * (p.Pos.z - eye.z);
            mustGiveWay = false; float aside = p.Room > 0f && d2 < 60f * 60f ? Aside(p) : 0f;
            if (p.Fresh) { p.Aside = aside; p.AsideV = 0f; }
            else if (dt > 0f)
            {
                // Sideways only as part of walking: who stands still stays put, unless they must be back on their line
                // or somebody comes who will not step aside.
                float most = Mathf.Abs(p.Aside) > p.Room ? AsideMS : Mathf.Clamp(0.7f * (p.Going.x * p.Ahead.x + p.Going.y * p.Ahead.y), mustGiveWay ? 0.35f : 0f, AsideMS);
                p.AsideV = Mathf.MoveTowards(p.AsideV, Mathf.Clamp((aside - p.Aside) * 7f, -most, most), AsideMS2 * dt);
                p.Aside += Mathf.Clamp(p.AsideV, -most, most) * dt;
            }
            p.Fresh = false;
            Vector3 at = p.Pos + new Vector3(-p.Ahead.y, 0f, p.Ahead.x) * p.Aside + new Vector3(p.Slip.x, 0f, p.Slip.y);

            // Far off, every third frame is enough: nobody can tell, and it is most of the people.
            p.Due += dt;
            if (!p.Unposed && dt > 0f && d2 > 45f * 45f && (frame + p.I) % 3 != 0) return;
            var st = sim.Pedestrians[p.I]; var spec = track.Pedestrians[p.I]; var doing = PedestrianFigure.Doing.Strolling; float share = 0f;
            if (st.Active && spec.Loop == null && OnCrossing(st.Pos)) { doing = PedestrianFigure.Doing.Crossing; share = Crossed(spec, st); }
            else if (!st.Active && spec.Loop == null && ByCrossing(st.Pos))
            {
                // At the kerb, and stepping out within the second they stand there (PedestrianSpec.KerbS).
                for (float s = 0.1f; s <= 1.05f; s += 0.1f)
                    if (sim.PedestrianAt(p.I, sim.Time + s).Active) { doing = PedestrianFigure.Doing.AboutToCross; share = 1f - s; break; }
            }
            p.Fig.Pose(at, p.Yaw, doing, share, p.Due); p.Due = 0f; p.Unposed = false;
        }

        static float Crossed(PedestrianSpec spec, PedestrianState st)
        {
            Vec2 ab = spec.B - spec.A; double l = ab.Length, t = ((st.Pos.X - spec.A.X) * ab.X + (st.Pos.Y - spec.A.Y) * ab.Y) / (l * l);
            return (float)(System.Math.Cos(st.Heading) * ab.X + System.Math.Sin(st.Heading) * ab.Y >= 0 ? t : 1 - t);
        }

        /// <summary>People who walk clockwise round a block have the houses on their right, close by (towngen.blocks_and_people);
        /// the others walk by the kerb, with the pavement on their left. 1: a wall on the right.</summary>
        float WallOn(WalkLoop loop)
        {
            float on; if (wallOn.TryGetValue(loop, out on)) return on;
            double area = 0; const int n = 16;
            for (int i = 0; i < n; i++)
            {
                double h; Vec2 a = loop.At(loop.Length * i / n, out h), b = loop.At(loop.Length * (i + 1) / n, out h);
                area += a.X * b.Y - b.X * a.Y;
            }
            return wallOn[loop] = area < 0 ? 1f : 0f;
        }

        /// <summary>How far to the left of their line they should be, to pass what stands or comes towards them: the place across
        /// the path that is free, or freest, and the least out of the way.</summary>
        float Aside(Person p)
        {
            way.Clear();
            int cx = (int)System.Math.Floor(p.Pos.x / Cell), cy = (int)System.Math.Floor(p.Pos.z / Cell);
            for (int x = cx - 1; x <= cx + 1; x++) for (int y = cy - 1; y <= cy + 1; y++)
            {
                List<Obstacle> l; if (!posts.TryGetValue(((long)x << 32) ^ (uint)y, out l)) continue;
                foreach (var o in l)
                {
                    // Half its size along and across the way they walk. A bike stand is 3.5 m long: it is in the way until its end.
                    float c = Mathf.Abs((float)o.Axis.X * p.Ahead.x + (float)o.Axis.Y * p.Ahead.y), n = Mathf.Sqrt(Mathf.Max(0f, 1f - c * c));
                    float along = o.IsBox ? c * (float)o.HalfLength + n * (float)o.HalfWidth : (float)o.Radius, across = o.IsBox ? n * (float)o.HalfLength + c * (float)o.HalfWidth : (float)o.Radius;
                    Meet(p, (float)o.Center.X, (float)o.Center.Y, across + 0.25f, 3.2f, Vector2.zero, along, 2f);
                }
            }
            foreach (var q in list)
            {
                if (q == p || q.Fig == null) continue;
                float dx = q.Pos.x - p.Pos.x, dz = q.Pos.z - p.Pos.z; if (dx * dx + dz * dz > 16f) continue;
                bool friends = q.Group != null && q.Group == p.Group, meeting = q.Ahead.x * p.Ahead.x + q.Ahead.y * p.Ahead.y < 0f;
                bool stays = q.Room <= 0f || q.Going.sqrMagnitude < 0.09f;   // will not step aside, so it is up to this one
                if (q.Room <= 0f && dx * dx + dz * dz < 6f) mustGiveWay = true;
                Meet(p, q.Pos.x - q.Ahead.y * q.Aside, q.Pos.z + q.Ahead.x * q.Aside, friends ? 0.5f : 0.62f, meeting ? 3.4f : stays ? 2.6f : 1.8f, q.Going, 0f, stays ? 2.2f : 1f);
            }
            if (way.Count == 0) return 0f;

            float left = p.Room, right = -(p.WallOn > 0f ? Mathf.Min(ByWall, p.Room) : p.Room), best = 0f, least = Cost(0f, p);
            for (int i = -2; i < way.Count * 2; i++)
            {
                float at = i == -2 ? right : i == -1 ? left : way[i / 2].At + (i % 2 == 0 ? -1.02f : 1.02f) * way[i / 2].Room;
                if (at > left || at < right) continue;
                float c = Cost(at, p); if (c < least) { least = c; best = at; }
            }
            return best;
        }

        // Being too close counts most; then how far it is out of the way, a change of mind, and passing on the left.
        float Cost(float at, Person p)
        {
            float c = Mathf.Abs(at) * 0.12f + Mathf.Abs(at - p.Aside) * 0.14f + (at > 0f ? 0.02f : 0f);
            foreach (var w in way)
            {
                c += Mathf.Max(0f, w.Room - Mathf.Abs(at - w.At)) * w.Weight;
                if (w.Beside && (at - w.At) * (p.Aside - w.At) < 0f) c += 0.6f;   // to the other side, right through them
            }
            return c;
        }

        void Meet(Person p, float x, float z, float room, float reach, Vector2 going, float along = 0f, float weight = 1f)
        {
            float dx = x - p.Pos.x, dz = z - p.Pos.z, ahead = dx * p.Ahead.x + dz * p.Ahead.y;
            ahead = ahead > along ? ahead - along : ahead < -along ? ahead + along : 0f;
            if (ahead > reach || ahead < (along > 0f ? -0.3f : -0.7f)) return;
            // Where they will be across the path by the time we get there: somebody may be walking out of it, or into it.
            float closing = (p.Going.x - going.x) * p.Ahead.x + (p.Going.y - going.y) * p.Ahead.y, soon = Mathf.Clamp(ahead / Mathf.Max(closing, 0.4f), 0f, 1.5f);
            float across = going.y * p.Ahead.x - going.x * p.Ahead.y;
            way.Add(new InTheWay { At = dz * p.Ahead.x - dx * p.Ahead.y + across * soon, Room = room, Weight = weight * (1f - 0.6f * Mathf.Clamp01(ahead / reach)), Beside = Mathf.Abs(ahead) < 0.6f });
        }

        bool OnCrossing(Vec2 p) { return Beside(p, 0); }
        bool ByCrossing(Vec2 p) { return Beside(p, 4); }

        /// <summary>On a zebra, or within so many metres of either end of it.</summary>
        bool Beside(Vec2 p, double beyond)
        {
            foreach (var c in track.Crossings)
            {
                Vec2 ab = c.B - c.A, ap = p - c.A; double l = ab.Length; if (l < 1e-6) continue;
                double t = (ap.X * ab.X + ap.Y * ab.Y) / l;
                if (t < -beyond || t > l + beyond) continue;
                if (System.Math.Abs(ap.X * ab.Y - ap.Y * ab.X) / l <= c.Width / 2) return true;
            }
            return false;
        }
    }
}
