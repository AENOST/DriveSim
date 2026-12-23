// What stands on the pavements, lies in the road and stands in the gardens (Kirill, 2026-12-23: "more details"). What the
// things look like is SwedishStreet.cs.
//
// Where: a strip 0.55 m from the kerb. Lamps and trees stand 2.4 m from it, people walk between that strip and the
// walls. Everything is below a driver's eyes except thin posts, the letter boxes and the parasols, whose cloth is above
// them. It all stays out of the corners at junctions, 12 m from a zebra and clear of road signs.
//
// It has its own random numbers: switching it off, or adding to it, moves no house and no tree.
using System.Collections.Generic;
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed partial class TownDressing
    {
        [Tooltip("Bikes, benches, flower tubs, signboards, lamps, manhole covers and flags (SwedishStreet.cs). Off = plain pavements and the old lamps.")]
        public bool StreetThings = true;

        static readonly Thing[] InCentre = { Thing.Bikes, Thing.Bikes, Thing.Bikes, Thing.Tub, Thing.Tub, Thing.Bench, Thing.Bin, Thing.Board, Thing.Board, Thing.Cafe, Thing.Cafe, Thing.Bollards, Thing.LetterBox, Thing.ElectricBox };
        static readonly Thing[] InTown = { Thing.Bikes, Thing.Bikes, Thing.Tub, Thing.Bench, Thing.Bin, Thing.Board, Thing.ElectricBox, Thing.LetterBox };
        const float StripM = 0.55f, ZebraClearM = 12f, SignClearM = 2.2f;
        System.Random deco; int things;

        IEnumerable<float> StreetLife(List<KeyValuePair<Lane, float>> roads, Track track)
        {
            things = 0; if (!StreetThings) yield break;
            deco = new System.Random(Hash(track.Id) ^ 0x5eed);
            var clear = new Placed();   // x, z, metres to keep
            foreach (var s in track.Signs) clear.Add(new Vector3((float)s.Pos.X, (float)s.Pos.Y, SignClearM));
            var zebras = new List<Vector2>(); foreach (var x in track.Crossings) zebras.Add((P(x.A) + P(x.B)) * 0.5f);
            for (int q = 0; q < roads.Count; q++)
            {
                Lane lane = roads[q].Key; float hw = roads[q].Value; if (lane.IsRing) continue;
                yield return (float)q / roads.Count;
                InTheRoad(lane, hw, zebras);
                if (roadRural[q] || PavementWidth < 2.5f) continue;
                for (int side = -1; side <= 1; side += 2)
                    for (double s = 8 + deco.NextDouble() * 6; s < lane.Length - 8; )
                    {
                        Vector2 a = P(lane.PointAt(s)), d = (P(lane.PointAt(s + 0.5)) - a).normalized, out_ = new Vector2(-d.y, d.x) * side; float r = Density(a);
                        if (r > 0.65f) { s += 40 + deco.NextDouble() * 60; if (deco.NextDouble() < 0.5) TryThing(Thing.ElectricBox, a + out_ * (hw + StripM), -out_, d, clear, zebras); continue; }
                        var from = r < 0.3f ? InCentre : InTown;
                        bool put = TryThing(from[deco.Next(from.Length)], a + out_ * (hw + StripM), -out_, d, clear, zebras);
                        s += put ? (r < 0.3f ? 6 + deco.NextDouble() * 9 : 10 + deco.NextDouble() * 15) : 3;
                    }
            }
            foreach (var l in lots)   // villas: a letter box at the gate, a wheelie bin by the wall, now and then a flag
            {
                if (l.Kind != HouseKind.Villa && l.Kind != HouseKind.Cottage) continue;
                Vector2 gate = l.P + l.Front * (l.D * 0.5f + 3.55f) + l.Along * 1.05f, bin = l.P + l.Front * (l.D * 0.5f + 0.45f) - l.Along * (l.W * 0.5f - 0.6f), pole = l.P + l.Front * (l.D * 0.5f + 2.2f) + l.Along * (l.W * 0.5f - 1.4f);
                if (deco.NextDouble() < 0.75) InGarden(Thing.GardenPost, gate, l.Front, 0.2f);
                if (deco.NextDouble() < 0.5) InGarden(Thing.WheelBin, bin, l.Front, 0.25f);
                if (deco.NextDouble() < 0.14) InGarden(Thing.Flagpole, pole, l.Front, 0.3f);
            }
        }

        static float HalfLength(Thing t)
        {
            switch (t) { case Thing.Bikes: return 1.75f; case Thing.Cafe: return 1.75f; case Thing.Bollards: return 1.65f; case Thing.Bench: return 0.95f; case Thing.Tub: return 0.65f; case Thing.ElectricBox: return 0.55f; default: return 0.3f; }
        }

        bool TryThing(Thing t, Vector2 p, Vector2 toRoad, Vector2 along, Placed clear, List<Vector2> zebras)
        {
            float half = HalfLength(t);
            for (int e = -1; e <= 1; e++)
            {
                Vector2 q = p + along * (half * e);
                float edge = RoadEdge(q); if (edge < StripM - 0.15f || edge > StripM + 0.25f || !ClearOfJunctions(q) || !Free(q, 0.35f)) return false;
                foreach (var c in clear.Near(q)) if ((new Vector2(c.x, c.y) - q).sqrMagnitude < c.z * c.z) return false;
            }
            foreach (var z in zebras) if ((z - p).sqrMagnitude < (ZebraClearM + half) * (ZebraClearM + half)) return false;
            Put(t, p, toRoad, KerbHeight);
            placed.Add(new Vector3(p.x, p.y, half + 0.3f));
            Solids.Add(Obstacle.Box(new Vec2(p.x, p.y), new Vec2(along.x, along.y), half, 0.3f));
            return true;
        }

        void InGarden(Thing t, Vector2 p, Vector2 front, float r)
        {
            if (RoadEdge(p) < PavementWidth + 0.2f || !Free(p, r)) return;
            Put(t, p, front, 0f); placed.Add(new Vector3(p.x, p.y, r));
            Solids.Add(Obstacle.Circle(new Vec2(p.x, p.y), r));
        }

        /// <summary>Manhole covers in the lanes, gullies at the kerb, sealed cracks and patched trenches. Flat: nothing to hit.</summary>
        void InTheRoad(Lane lane, float hw, List<Vector2> zebras)
        {
            for (double s = 6 + deco.NextDouble() * 14; s < lane.Length - 6; s += 9 + deco.NextDouble() * 16)
            {
                Vector2 a = P(lane.PointAt(s)), d = (P(lane.PointAt(s + 0.5)) - a).normalized, left = new Vector2(-d.y, d.x); double k = deco.NextDouble(); float side = deco.NextDouble() < 0.5 ? -1f : 1f;
                Thing t = k < 0.26 ? Thing.Manhole : k < 0.5 ? Thing.Gully : k < 0.88 ? Thing.Seal : Thing.Patch;
                float off = t == Thing.Gully ? hw - 0.32f : hw * (0.25f + 0.4f * (float)deco.NextDouble());
                if (t == Thing.Manhole || t == Thing.Gully) off = Mathf.Min(off, hw - 0.32f); else off = Mathf.Min(off, hw - 1.0f);
                if (!ClearOfJunctions(a) || zebras.Exists(z => (z - a).sqrMagnitude < 36f)) { deco.Next(); continue; }   // never under a stop line or a zebra
                Put(t, a + left * (side * off), left, 0.034f);   // the road itself is drawn at 0.02 (SandboxSceneBuilder), its paint from 0.045
            }
        }

        void Put(Thing t, Vector2 p, Vector2 front, float y) { things++; SquareAt(p).Extras.Add(new Lot { Extra = 5, Thing = t, P = p, Front = front, W = y, Seed = deco.Next() }); }
    }
}
