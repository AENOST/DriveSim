// Puts the simulation's people on screen. A town has two or three thousand of them; only the nearest few dozen have a
// body, taken from a small stock and given back when they are out of sight, so the cost is the same however big the
// town is. Somebody using a crossing always comes before somebody on the pavement: the learner has to see them.
//
// On the pavement people keep out of each other's way and round trees and lamp posts. That moves only the drawing, by
// at most 35 cm, and never anybody who is crossing or about to: there the picture is exactly what is judged.
using System.Collections.Generic;
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class PeopleView
    {
        // Bodies at once, and how far off people on the pavement are drawn. Not yet measured on a phone.
        const int Most = 90, MostPhone = 34;
        const float FarM = 170f, FarPhoneM = 95f, TurnDegS = 260f, AsideMS = 0.9f, MostAside = 0.35f;
        const int NewPerFrame = 3;

        sealed class Person
        {
            public int I, Look, Seen; public PedestrianFigure Fig; public Vector3 Pos; public float Yaw, Aside, Y, Score, Due;
            public Vector2 Ahead; public bool Free, Fresh; public string Group;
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

        public PeopleView(Track track, Transform parent, IList<Obstacle> solids)
        {
            this.track = track; this.parent = parent;
            prev = new Vec2[track.Pedestrians.Count]; onPath = new bool[prev.Length];
            if (solids != null) foreach (var o in solids)
            {
                if (o.Radius > 1.2) continue;   // trees, posts, bins, benches; nobody walks into houses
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
                    p = new Person { I = i, Look = PedestrianFigure.LookOf(track.Pedestrians[i].Id), Fresh = true, Group = track.Pedestrians[i].Group };
                    shown[i] = p; list.Add(p); onPath[i] = false;
                }
                p.Seen = round; p.Score = wanted[n].Score;
            }
            for (int n = list.Count - 1; n >= 0; n--)
            {
                var p = list[n]; if (p.Seen == round) continue;
                if (p.Fig != null)
                {
                    Stack<PedestrianFigure> s; if (!stock.TryGetValue(p.Look, out s)) stock[p.Look] = s = new Stack<PedestrianFigure>();
                    p.Fig.gameObject.SetActive(false); s.Push(p.Fig);
                }
                shown.Remove(p.I); list.RemoveAt(n);
            }
            list.Sort(NearestPerson);   // the nearest are dressed first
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
                p.Fig.Become(track.Pedestrians[p.I].Id, p.Look);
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
            float y = OnCrossing(st.Pos) ? 0f : 0.12f; p.Y = p.Fresh ? y : Mathf.MoveTowards(p.Y, y, 0.55f * dt);
            p.Pos = new Vector3((float)at.X, p.Y, (float)at.Y);
            p.Ahead = new Vector2((float)System.Math.Cos(st.Heading), (float)System.Math.Sin(st.Heading));
            // Only somebody clear of any crossing may step aside.
            p.Free = !st.Active && (spec.Loop != null || Vec2.Distance(st.Pos, spec.A) > 2 && Vec2.Distance(st.Pos, spec.B) > 2);
        }

        void Step(Simulation sim, Person p, Vector3 eye, float dt)
        {
            float d2 = (p.Pos.x - eye.x) * (p.Pos.x - eye.x) + (p.Pos.z - eye.z) * (p.Pos.z - eye.z);
            float aside = p.Free && d2 < 60f * 60f ? Aside(p) : 0f;
            p.Aside = p.Fresh ? aside : Mathf.MoveTowards(p.Aside, aside, AsideMS * dt);
            p.Fresh = false;
            Vector3 at = p.Pos + new Vector3(-p.Ahead.y, 0f, p.Ahead.x) * p.Aside;

            // Far off, every third frame is enough: nobody can tell, and it is most of the people.
            p.Due += dt;
            if (dt > 0f && d2 > 45f * 45f && (frame + p.I) % 3 != 0) return;
            var st = sim.Pedestrians[p.I]; var spec = track.Pedestrians[p.I]; var doing = PedestrianFigure.Doing.Strolling; float share = 0f;
            if (st.Active && spec.Loop == null && OnCrossing(st.Pos)) { doing = PedestrianFigure.Doing.Crossing; share = Crossed(spec, st); }
            else if (!st.Active && spec.Loop == null && ByCrossing(st.Pos))
            {
                // At the kerb, and stepping out within the second they stand there (PedestrianSpec.KerbS).
                for (float s = 0.1f; s <= 1.05f; s += 0.1f)
                    if (sim.PedestrianAt(p.I, sim.Time + s).Active) { doing = PedestrianFigure.Doing.AboutToCross; share = 1f - s; break; }
            }
            p.Fig.Pose(at, p.Yaw, doing, share, p.Due); p.Due = 0f;
        }

        static float Crossed(PedestrianSpec spec, PedestrianState st)
        {
            Vec2 ab = spec.B - spec.A; double l = ab.Length, t = ((st.Pos.X - spec.A.X) * ab.X + (st.Pos.Y - spec.A.Y) * ab.Y) / (l * l);
            return (float)(System.Math.Cos(st.Heading) * ab.X + System.Math.Sin(st.Heading) * ab.Y >= 0 ? t : 1 - t);
        }

        /// <summary>How far to the left of their way they should be, to pass what stands or comes towards them.</summary>
        float Aside(Person p)
        {
            float left = 0f, right = 0f;
            int cx = (int)System.Math.Floor(p.Pos.x / Cell), cy = (int)System.Math.Floor(p.Pos.z / Cell);
            for (int x = cx - 1; x <= cx + 1; x++) for (int y = cy - 1; y <= cy + 1; y++)
            {
                List<Obstacle> l; if (!posts.TryGetValue(((long)x << 32) ^ (uint)y, out l)) continue;
                foreach (var o in l) Avoid(p, (float)o.Center.X, (float)o.Center.Y, (float)(o.IsBox ? System.Math.Max(o.HalfWidth, 0.2) : o.Radius) + 0.33f, 1.5f, ref left, ref right);
            }
            foreach (var q in list)
            {
                if (q == p || q.Fig == null || q.Group != null && q.Group == p.Group) continue;
                float dx = q.Pos.x - p.Pos.x, dz = q.Pos.z - p.Pos.z; if (dx * dx + dz * dz > 9f) continue;
                Avoid(p, q.Pos.x, q.Pos.z, 0.6f, 2.2f, ref left, ref right);
            }
            return Mathf.Clamp(left - right, -MostAside, MostAside);
        }

        static void Avoid(Person p, float x, float z, float room, float reach, ref float left, ref float right)
        {
            float dx = x - p.Pos.x, dz = z - p.Pos.z, ahead = dx * p.Ahead.x + dz * p.Ahead.y, side = -dx * p.Ahead.y + dz * p.Ahead.x;   // side: how far left of me it is
            float near = 1f - Mathf.Abs(ahead) / reach; if (near <= 0f || Mathf.Abs(side) >= room) return;
            float push = (room - Mathf.Abs(side)) * Mathf.SmoothStep(0f, 1f, near * 1.8f);
            if (side > 0f) right = Mathf.Max(right, push); else left = Mathf.Max(left, push);   // straight ahead: both step to their left, and so apart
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
