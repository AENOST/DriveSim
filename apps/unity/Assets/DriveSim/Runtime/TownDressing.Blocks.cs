// What fills the blocks behind the street fronts (Kirill, 2027-01-02: "many more buildings", a livelier town). Before this
// the middle of most blocks was grass.
//
// By ring, as the fronts are: behind the centre car parks and now and then a tower; in the middle ring apartment blocks or
// towers among trees, seen over the low wooden streets; at the edge a second and third row of villas. All of it is placed
// after every street front, and only where its whole footprint is free, so no front and no sight line is changed by it.
//
// Streets are 9 m wide with no room to park along the kerb, so parked cars stand in car parks and in villa drives.
using System.Collections.Generic;
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed partial class TownDressing
    {
        static bool OpenGround(HouseKind k) { return k == HouseKind.CarPark || k == HouseKind.Plaza; }

        IEnumerable<float> Blocks(List<KeyValuePair<Lane, float>> roads)
        {
            for (int q = 0; q < roads.Count; q++)
            {
                if (roadRural[q] || roads[q].Key.IsRing) continue;
                for (int side = -1; side <= 1; side += 2) for (int depth = 0; depth < 2; depth++) Deep(roads[q].Key, roads[q].Value, side, depth);
                yield return (float)q / roads.Count;
            }
        }

        /// <summary>A row of houses inside the blocks along one side of a street; depth 1 is further in than 0.</summary>
        void Deep(Lane lane, float hw, int side, int depth)
        {
            double s = 22 + R() * 12;
            while (s < lane.Length - 18)
            {
                Vector2 a = P(lane.PointAt(s)), along = (P(lane.PointAt(System.Math.Min(s + 1, lane.Length))) - P(lane.PointAt(s - 1))).normalized, out_ = new Vector2(-along.y, along.x) * side; float r = Density(a);
                HouseKind kind; float w, d, off, gap; int cell = Mathf.Abs(Hash("yard" + Mathf.FloorToInt(a.x / 170f) + ":" + Mathf.FloorToInt(a.y / 170f))) % 10;
                if (r > 0.65f) { kind = R() < 0.5f ? HouseKind.Villa : HouseKind.Cottage; w = 8.8f + R() * 2.4f; d = R() < 0.5f ? 7.6f : 8.3f; off = (depth == 0 ? 29f : 47f) + R() * 3f; gap = 6f + R() * 7f; }
                else if (r < 0.3f) { bool tower = cell < 3 && R() < 0.3f; kind = tower ? HouseKind.Tower : HouseKind.CarPark; w = tower ? 19f : 19f + R() * 10f; d = tower ? 17f : 16.5f; off = depth == 0 ? 47f : 62f; gap = tower ? 30f : 8f + R() * 14f; }
                else if (depth == 1 || R() < 0.22f) { kind = HouseKind.CarPark; w = 16f + R() * 11f; d = R() < 0.5f ? 16.5f : 9f; off = depth == 0 ? 46f : 64f; gap = 8f + R() * 16f; }
                else if (cell < 4) { kind = HouseKind.Tower; w = 19f; d = 17f; off = 48f; gap = 26f + R() * 12f; }
                else { kind = HouseKind.Lamell; w = 24f + R() * 8f; d = 11f; off = 46f; gap = 12f + R() * 8f; }
                w = Snap(w); Vector2 p = a + out_ * (hw + off);
                bool built = AddLot(kind, p, -out_, w, d, kind == HouseKind.Villa || kind == HouseKind.Cottage ? 9f : 13f, true);
                if (built && !OpenGround(kind))
                    for (int t = 0; t < 2; t++) { Vector2 g = p + along * ((w * 0.5f + 3.5f) * (t == 0 ? -1f : 1f)) - out_ * ((R() - 0.5f) * d); if (R() < 0.6f && RoadEdge(g) > 5f && Free(g, 1.8f)) Tree(g, 0.9f + R() * 0.5f, 1); }
                s += built ? w + gap : 7.0;
            }
        }

        /// <summary>One church, as near the middle of town as there is room for it at a street.</summary>
        void Church(List<KeyValuePair<Lane, float>> roads)
        {
            const float w = 14f, d = 34f; float best = townRadius * 0.45f; Vector2 at = Vector2.zero, front = Vector2.zero;
            for (int q = 0; q < roads.Count; q++)
            {
                if (roadRural[q] || roads[q].Key.IsRing || roads[q].Key.Length < 60) continue; Lane lane = roads[q].Key;
                for (double s = 30; s < lane.Length - 30; s += 6) for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 a = P(lane.PointAt(s)), along = (P(lane.PointAt(s + 1)) - a).normalized, out_ = new Vector2(-along.y, along.x) * side, p = a + out_ * (roads[q].Value + PavementWidth + 7f + d * 0.5f); float m = (p - townCentre).magnitude;
                    if (m >= best || JunctionWithin(a, 30f)) continue;
                    bool free = true; for (int k = -2; k <= 2 && free; k++) for (int z = -1; z <= 1; z++) if (RoadEdge(p + along * (w * 0.5f * k * 0.5f) + out_ * (d * 0.5f * z)) < 9f) { free = false; break; }
                    if (free) { best = m; at = p; front = -out_; }
                }
            }
            if (front == Vector2.zero) return;
            if (AddLot(HouseKind.Church, at, front, w, d, 6f)) Ground(Gravel, at + front * (d * 0.5f), new Vector2(front.y, -front.x), -front, 2f, 7f, 0.03f);
        }

        /// <summary>A gap in a street front: a car park in the town, in the centre now and then a square. Gives how wide it became, or 0.</summary>
        float Gap(Lane lane, float hw, int side, double s, float r)
        {
            bool square = r < 0.3f && R() < 0.45f; float w = square ? 26f + R() * 5f : 17f + R() * 7f, d = square ? 21f : 16.5f; w = Snap(w); double mid = s + w * 0.5;
            if (mid + w * 0.5 > lane.Length - 1) return 0f;
            Vector2 a = P(lane.PointAt(mid)), along = (P(lane.PointAt(mid + 1)) - P(lane.PointAt(mid - 1))).normalized, out_ = new Vector2(-along.y, along.x) * side;
            return AddLot(square ? HouseKind.Plaza : HouseKind.CarPark, a + out_ * (hw + PavementWidth + 0.05f + d * 0.5f), -out_, w, d, PavementWidth - 0.2f) ? w : 0f;
        }

        /// <summary>What is solid on open ground: each car and each stall, not the ground.</summary>
        void OpenSolids(Lot l)
        {
            if (l.Kind == HouseKind.CarPark) foreach (var c in SwedishHouse.CarsIn(l.W, l.D, l.Seed)) SolidAt(l, c.At, 0.92f, 2.3f);
            else { foreach (var p in SwedishHouse.StallsIn(l.W, l.D)) SolidAt(l, p, 1.5f, 1.2f); SolidAt(l, new Vector2(0f, 1f), 1.6f, 1.6f); }
        }

        void SolidAt(Lot l, Vector2 at, float halfAlong, float halfDeep)
        {
            Vector2 p = l.P + l.Along * at.x + l.Front * at.y;
            Solids.Add(Obstacle.Box(new Vec2(p.x, p.y), new Vec2(l.Along.x, l.Along.y), halfAlong, halfDeep));
        }

        /// <summary>A car in a villa's drive, nose in or out.</summary>
        void CarInDrive(Vector2 p, Vector2 out_)
        {
            foreach (float k in new[] { -1.6f, 0f, 1.6f }) if (RoadEdge(p + out_ * k) < PavementWidth + 0.9f || !Free(p + out_ * k, 0.95f)) return;
            SquareAt(p).Extras.Add(new Lot { Extra = 6, P = p, Front = R() < 0.6f ? out_ : -out_, Seed = rng.Next() });
            placed.Add(new Vector3(p.x, p.y, 2.2f)); Solids.Add(Obstacle.Box(new Vec2(p.x, p.y), new Vec2(-out_.y, out_.x), 0.92f, 2.3f));
        }
    }
}
