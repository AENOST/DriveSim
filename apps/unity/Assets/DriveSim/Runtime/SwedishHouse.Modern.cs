// The rest of a mid-size Swedish town (Kirill, 2027-01-02: "many more buildings", a town that feels like Orebro):
//
//   Office     modern block in the centre, 5-8 floors, glass at street level, flat roof
//   Lamell     1950s-70s apartment block, 3-4 floors, stacks of balconies, flat roof
//   Tower      punkthus: 8-11 floors, seen over the roofs of the low streets
//   Church     brick church with a steep copper spire; one in a town
//   CarPark    marked bays with parked cars in most of them
//   Plaza      a small square: paving, market stalls, benches, a cafe
//
// and the parked car itself. Same rules as the other kinds: two versions from one code path, nothing here touches the
// simulation (the caller registers what is solid).
using System.Collections.Generic;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed partial class SwedishHouse
    {
        // ---- LOOK: the Visual lane may change anything between here and END LOOK. Rules: docs/agents/figures.md
        static readonly Color[] OfficeWalls = { C(206, 200, 188), C(168, 128, 106), C(226, 224, 216), C(122, 126, 130), C(190, 168, 138) };
        static readonly Color[] LamellWalls = { C(226, 204, 150), C(206, 164, 132), C(222, 218, 206), C(196, 204, 196), C(214, 186, 150) };
        static readonly Color[] TowerWalls = { C(224, 216, 198), C(206, 190, 166), C(198, 206, 208), C(218, 190, 158) };
        static readonly Color Asphalt = C(86, 88, 92), RoofFelt = C(74, 76, 80), Glass = C(30, 38, 46), Tyre = C(24, 25, 27), Copper = C(112, 158, 138);
        static readonly Color[] StallCloth = { C(176, 46, 42), C(46, 92, 140), C(222, 176, 66), C(64, 120, 78), C(226, 222, 210) };
        // ---- END LOOK

        void Office(float w, float d, int free)
        {
            bool brick = Chance(0.3f); int floors = 5 + rng.Next(4); const float ground = 4.2f, fh = 3.4f; float top = ground + (floors - 1) * fh + 0.3f;
            Color wall = brick ? C(206, 160, 140) : Pick(OfficeWalls), dark = C(58, 62, 66); Surf s = brick ? Surf.Brick : Surf.Plaster; bool dressed = Chance(0.5f);
            float[] xs = Bays(w, 3.0f); int n = xs.Length, door = n / 2; float bay = w / n; var street = Front(w, d); Color dc = Pick(Doors);
            var win = new Win { W = bay - 0.7f, H = 1.9f, Recess = 0.14f, Frame = dark, Style = 0, Panes = 2 };
            var open = new List<Hole>();
            for (int k = 0; k < n; k++) open.Add(k == door ? new Hole { X = xs[k], Y = 0.1f, W = 1.7f, H = 2.9f, Kind = 1 } : new Hole { X = xs[k], Y = 0.35f, W = bay - 0.35f, H = 2.9f, Kind = 2 });
            WallWith(street, dressed ? Surf.Stone : Surf.Plaster, dressed ? Granite : dark, 0f, w, 0f, ground, open, win, dc);
            int name = rng.Next(8);
            ShopSide(street, xs, 0, door - 1, bay, name, false, White, 3.42f); ShopSide(street, xs, door + 1, n - 1, bay, (name + 3) % 8, false, White, 3.42f);
            for (int f = 1; f < floors; f++)
            {
                float y0 = ground + (f - 1) * fh; open = new List<Hole>();
                for (int k = 0; k < n; k++) open.Add(new Hole { X = xs[k], Y = y0 + 0.9f, W = bay - 0.7f, H = 1.9f });
                WallWith(street, s, wall, 0f, w, y0, f == floors - 1 ? top : y0 + fh, open, win, dc);
                Band(street, w, y0 - 0.06f, 0.16f, 0.07f, Surf.Plaster, Color.Lerp(wall, White, 0.45f));
            }
            BackAndEnds(w, d, 0f, top, s, wall, floors, fh, ground, xs, win, free);
            FlatRoof(w, d, top, dark);
        }

        /// <summary>An apartment block: bays 3.2 m, a door per stair, balconies above each other beside it.</summary>
        void Apartments(float w, float d, int floors, Color wall, Surf s)
        {
            const float ground = 3.0f, fh = 2.75f; float top = ground + (floors - 1) * fh + 0.35f; Color front = Pick(BalconyFronts), dc = Pick(Doors);
            float[] xs = Bays(w, 3.2f); int n = xs.Length; var street = Front(w, d);
            var win = new Win { W = 1.7f, H = 1.3f, Recess = 0.1f, Frame = White, Casing = Color.Lerp(wall, White, 0.5f), Style = 0, Panes = 2 };
            for (int f = 0; f < floors; f++)
            {
                float y0 = f == 0 ? 0f : ground + (f - 1) * fh, y1 = f == floors - 1 ? top : ground + f * fh; var open = new List<Hole>();
                for (int k = 0; k < n; k++)
                {
                    bool stair = k % 4 == 1, out_ = f > 0 && (k % 4 == 0 || k % 4 == 2);
                    if (stair) open.Add(f == 0 ? new Hole { X = xs[k], Y = 0.1f, W = 1.5f, H = 2.4f, Kind = 1 } : new Hole { X = xs[k], Y = y0 - 0.2f, W = 1.0f, H = 1.5f });
                    else open.Add(new Hole { X = xs[k], Y = out_ ? y0 + 0.15f : y0 + (f == 0 ? 1.25f : 0.95f), W = out_ ? 2.0f : 1.7f, H = out_ ? 2.1f : 1.3f });
                    if (out_) Balcony(street, xs[k], y0 + 0.05f, 2.8f, 1.3f, front);
                    if (stair && f == 0) Slab(street, xs[k], 2.65f, 2.2f, 0.12f, 1.1f, Surf.Plaster, C(120, 124, 126));
                }
                WallWith(street, s, wall, 0f, w, y0, y1, open, win, dc);
            }
            Plinth(w, d, 0.5f);
            BackAndEnds(w, d, 0f, top, s, wall, floors, fh, ground, xs, win, 3);
            FlatRoof(w, d, top, C(96, 98, 100));
        }

        void Lamell(float w, float d) { bool brick = Chance(0.45f); Apartments(w, d, 3 + rng.Next(2), brick ? C(222, 184, 128) : Pick(LamellWalls), brick ? Surf.Brick : Surf.Plaster); }
        void PointBlock(float w, float d) { bool brick = Chance(0.25f); Apartments(w, d, 8 + rng.Next(4), brick ? C(214, 172, 128) : Pick(TowerWalls), brick ? Surf.Brick : Surf.Plaster); }

        void FlatRoof(float w, float d, float top, Color edge)
        {
            Box(Surf.Metal, edge, 0f, top, 0f, w + 0.14f, 0.38f, d + 0.14f, true);
            Box(Surf.Plaster, RoofFelt, w * (Rand() - 0.5f) * 0.4f, top + 0.38f, -d * 0.12f, Mathf.Min(5f, w * 0.35f), 2.3f, Mathf.Min(4.5f, d * 0.45f), false);
            if (detail) for (int k = 0; k < 3; k++) Box(Surf.Metal, Zinc, w * (k - 1) * 0.28f, top + 0.38f, d * 0.22f, 0.5f, 0.7f, 0.5f, false);
            Height = top + 2.7f;
        }

        void ChurchHouse(float w, float d)
        {
            const float top = 8.5f, pitch = 50f, t = 7f, wallTop = 21f; Color brick = C(208, 148, 122), stone = C(206, 200, 188);
            float nave = d - t; eave = top;   // the tower stands to the street, the nave behind it
            var win = new Win { W = 1.3f, H = 4.6f, Recess = 0.3f, Frame = C(70, 74, 76), Casing = stone, Style = 1, Panes = 2, Bars = 5 };
            foreach (int side in new[] { -1, 1 })
            {
                var f = new Face(L(side * w * 0.5f, 0f, -d * 0.5f), Vector3.forward, new Vector3(side, 0f, 0f)); var open = new List<Hole>();
                foreach (float x in Bays(nave, 5f)) { open.Add(new Hole { X = x, Y = 2.2f, W = 1.3f, H = 4.6f }); Slab(f, Mathf.Min(nave - 0.5f, x + 2.4f), 0f, 0.8f, 6.8f, 0.6f, Surf.Brick, brick); }
                WallWith(f, Surf.Brick, brick, 0f, nave, 0f, top, open, win, Black);
            }
            WallQuad(Back(w, d), Surf.Brick, brick, 0f, w, 0f, top);
            WallQuad(new Face(L(-w * 0.5f, 0f, d * 0.5f - t), Vector3.right, Vector3.forward), Surf.Brick, brick, 0f, w, 0f, top);
            GableRoof(0f, -t * 0.5f, nave, w, top, pitch, false, 0.2f, 0.3f, Surf.Metal, Copper, Surf.Brick, brick, stone);
            eave = -1f;
            for (int q = 0; q < 4; q++)
            {
                Vector3 n = q == 0 ? Vector3.forward : q == 1 ? Vector3.back : q == 2 ? Vector3.left : Vector3.right, r = q < 2 ? Vector3.right : Vector3.forward;
                var f = new Face(L(0f, 0f, d * 0.5f - t * 0.5f) + n * (t * 0.5f) - r * (t * 0.5f), r, n); var open = new List<Hole>();
                if (q == 0) open.Add(new Hole { X = t * 0.5f, Y = 0.3f, W = 2.2f, H = 3.6f, Kind = 1 });
                WallWith(f, Surf.Brick, brick, 0f, t, 0f, 8f, open, win, C(84, 56, 38));
                WallWith(f, Surf.Brick, brick, 0f, t, 8f, wallTop, new List<Hole> { new Hole { X = t * 0.33f, Y = 15.5f, W = 1.1f, H = 3.2f }, new Hole { X = t * 0.67f, Y = 15.5f, W = 1.1f, H = 3.2f } }, win, Black);
                Band(f, t, 14.6f, 0.3f, 0.12f, Surf.Plaster, stone); Band(f, t, wallTop - 0.3f, 0.4f, 0.2f, Surf.Plaster, stone);
                Slab(f, t * 0.5f, 11.4f, 2f, 2f, 0.1f, Surf.Plaster, C(238, 236, 228)); Slab(f, t * 0.5f, 12.35f, 0.14f, 0.85f, 0.15f, Surf.Metal, Black); Slab(f, t * 0.5f + 0.3f, 12.33f, 0.6f, 0.13f, 0.15f, Surf.Metal, Black);
                Vector3 c = L(0f, wallTop, d * 0.5f - t * 0.5f), a = c + (n - r) * (t * 0.5f + 0.2f), b = c + (n + r) * (t * 0.5f + 0.2f);
                Tri(Surf.Metal, Copper, a, b, c + Vector3.up * 17f, n + Vector3.up * 0.2f);
            }
            Box(Surf.Metal, C(200, 170, 96), 0f, wallTop + 16.8f, d * 0.5f - t * 0.5f, 0.12f, 1.8f, 0.12f, false); Box(Surf.Metal, C(200, 170, 96), 0f, wallTop + 17.7f, d * 0.5f - t * 0.5f, 0.9f, 0.12f, 0.12f, true);
            Height = wallTop + 18.6f;
        }

        // ---- open ground between the houses

        public struct Parked { public Vector2 At; public bool Out; public int Seed; }   // At: x along the street, y towards it; Out: nose to the street
        const float StallM = 2.6f;

        /// <summary>Who stands in a car park this size: two rows nose to nose, or one if it is shallow. Three bays in four are
        /// taken. The layout asks too, so that what is drawn and what is solid are the same cars.</summary>
        public static List<Parked> CarsIn(float w, float d, int seed)
        {
            var r = new System.Random(seed); var all = new List<Parked>(); int n = Mathf.FloorToInt((w - 1.2f) / StallM);
            foreach (int row in d > 15f ? new[] { -1, 1 } : new[] { -1 })
                for (int k = 0; k < n; k++)
                {
                    bool taken = r.NextDouble() < 0.76, nose = r.NextDouble() < 0.5; int s = r.Next(); float y = row * (d * 0.5f - 3.1f) + (float)(r.NextDouble() - 0.5) * 0.4f;
                    if (taken) all.Add(new Parked { At = new Vector2((k - (n - 1) * 0.5f) * StallM, y), Out = nose, Seed = s });
                }
            return all;
        }

        void CarParkGround(float w, float d)
        {
            Box(Surf.Plaster, Asphalt, 0f, -0.2f, 0f, w, 0.235f, d, false); int n = Mathf.FloorToInt((w - 1.2f) / StallM);
            foreach (int row in d > 15f ? new[] { -1, 1 } : new[] { -1 })
                for (int k = 0; k <= n && detail; k++) QuadOut(Surf.Plaster, White, L((k - n * 0.5f) * StallM - 0.05f, 0.045f, row * (d * 0.5f - 3.1f) - 2.5f), L(0.1f, 0f, 0f), L(0f, 0f, 5f), Vector3.up);
        }

        /// <summary>Market stalls round an open middle. Their places come from here so the layout can make them solid.</summary>
        public static List<Vector2> StallsIn(float w, float d)
        {
            var all = new List<Vector2>(); int n = Mathf.FloorToInt((w - 4f) / 5f);
            for (int k = 0; k < n; k++) all.Add(new Vector2((k - (n - 1) * 0.5f) * 5f, -d * 0.5f + 5f));
            all.Add(new Vector2(-w * 0.5f + 3.5f, d * 0.5f - 6f)); all.Add(new Vector2(w * 0.5f - 3.5f, d * 0.5f - 6f));
            return all;
        }

        void PlazaGround(float w, float d, int seed)
        {
            Box(Surf.Stone, C(196, 190, 180), 0f, -0.2f, 0f, w, 0.3f, d, false);
            foreach (var p in StallsIn(w, d))
            {
                Color cloth = Pick(StallCloth); float x = p.x, z = p.y;
                Box(Surf.Panel, C(168, 124, 82), x, 0.1f, z + 0.5f, 2.8f, 0.85f, 0.9f, false);
                for (int k = 0; k < 5 && detail; k++) Box(Surf.Plaster, Pick(StallCloth), x - 1.1f + k * 0.55f, 0.95f, z + 0.5f, 0.42f, 0.16f, 0.7f, false);
                foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) Box(Surf.Metal, Zinc, x + sx * 1.45f, 0.1f, z + sz * 1.1f, 0.06f, 2.1f, 0.06f, false);
                foreach (int k in new[] { -1, 1 }) foreach (int up in new[] { -1, 1 }) QuadOut(Surf.Plaster, cloth, L(x - 1.65f, 2.1f + up * 0.01f, z + k * 1.35f), L(3.3f, 0f, 0f), L(0f, 0.7f, -k * 1.35f), L(0f, up, k * up * 0.5f));
                foreach (int e in new[] { -1, 1 }) Tri(Surf.Plaster, cloth, L(x + e * 1.65f, 2.1f, z - 1.35f), L(x + e * 1.65f, 2.1f, z + 1.35f), L(x + e * 1.65f, 2.8f, z), L(e, 0f, 0f));
            }
            // A granite fountain in the middle; what stands round it is the street's own.
            Box(Surf.Stone, Granite, 0f, 0.1f, 1f, 3.2f, 0.5f, 3.2f, false); Box(Surf.Plaster, C(92, 128, 140), 0f, 0.6f, 1f, 2.7f, 0.02f, 2.7f, false); Box(Surf.Stone, Granite, 0f, 0.6f, 1f, 0.7f, 1.3f, 0.7f, false);
            foreach (int e in new[] { -1, 1 })
            {
                Street(mesh, detail, Thing.Bench, origin + Turn(L(e * 3.4f, 0.1f, 1f)), Turn(L(-e, 0f, 0f)), seed + e);
                Street(mesh, detail, Thing.Cafe, origin + Turn(L(e * 5f, 0.1f, d * 0.5f - 1.6f)), az, seed + 5 + e);
                Street(mesh, detail, Thing.Tub, origin + Turn(L(e * 2f, 0.1f, d * 0.5f - 0.8f)), az, seed + 9 + e);
            }
        }

        // ---- a parked car

        /// <summary>A parked car, about 450 triangles near and 50 further off. Ordinary shapes, no make. type: 0 hatchback,
        /// 1 saloon, 2 estate, 3 SUV, -1 any.</summary>
        public static void Car(HouseMesh mesh, bool detail, Vector3 at, Vector3 nose, int seed, int type, Color paint)
        {
            var c = new SwedishHouse(mesh, detail, at, nose, seed); if (type < 0) type = c.rng.Next(4);
            float len = type == 0 ? 4.05f : type == 3 ? 4.5f : 4.65f, hw = type == 3 ? 0.93f : 0.9f, lift = type == 3 ? 0.14f : 0f, belt = 0.93f + lift, roof = (type == 3 ? 1.52f : 1.43f) + lift, hl = len * 0.5f;
            // Glasshouse along the car: foot of the rear window, rear and front of the roof, foot of the windscreen.
            float g0 = type == 1 ? -hl + 0.75f : -hl + 0.12f, g1 = type == 1 ? -hl + 1.45f : type == 0 ? -hl + 0.65f : -hl + 0.5f, g2 = hl - 2.05f, g3 = hl - 1.25f;
            if (!detail)
            {
                c.Box(Surf.Paint, paint, 0f, 0.25f + lift, 0f, 2f * hw, belt - 0.25f - lift, len, false); c.Box(Surf.Paint, Tyre, 0f, 0.02f, 0f, 1.7f * hw, 0.35f, len * 0.78f, false);
                c.Cabin(hw, belt, roof, g0, g1, g2, g3, paint); return;
            }
            float[] z = { -hl, -hl + 0.07f, -hl + 0.45f, -hl * 0.45f, 0f, hl - 1.25f, hl - 0.6f, hl - 0.16f, hl };
            float[] top = { belt - 0.14f, belt + 0.02f, belt + 0.03f, belt, belt - 0.01f, belt - 0.02f, belt - 0.12f, belt - 0.2f, belt - 0.34f };
            float[] wide = { 0.84f, 0.93f, 0.98f, 1f, 1f, 1f, 0.98f, 0.9f, 0.76f };
            var rings = new Vector3[z.Length][];
            for (int k = 0; k < z.Length; k++)
            {
                float h = hw * wide[k], low = 0.24f + lift, t = top[k];
                rings[k] = new[] { L(-h * 0.95f, low, z[k]), L(-h, low + 0.2f, z[k]), L(-h * 0.985f, t - 0.14f, z[k]), L(-h * 0.91f, t - 0.02f, z[k]), L(-h * 0.5f, t + 0.02f, z[k]), L(h * 0.5f, t + 0.02f, z[k]), L(h * 0.91f, t - 0.02f, z[k]), L(h * 0.985f, t - 0.14f, z[k]), L(h, low + 0.2f, z[k]), L(h * 0.95f, low, z[k]) };
            }
            c.Loft(Surf.Paint, paint, rings, 0.55f + lift);
            foreach (int e in new[] { 0, z.Length - 1 })
                for (int k = 1; k < 9; k++) c.Tri(Surf.Paint, paint, rings[e][0], rings[e][k], rings[e][k + 1], L(0f, 0f, e == 0 ? -1f : 1f));
            c.Cabin(hw, belt, roof, g0, g1, g2, g3, paint);
            foreach (int s in new[] { -1, 1 })
            {
                foreach (float wz in new[] { -hl + 0.82f, hl - 0.86f })
                {
                    float r = 0.32f + lift * 0.3f; c.Disc(L(s * (hw + 0.004f), r + 0.01f, wz), s, r + 0.065f, C(18, 19, 21)); c.Disc(L(s * (hw + 0.012f), r, wz), s, r, Tyre); c.Disc(L(s * (hw + 0.02f), r, wz), s, r * 0.66f, C(164, 168, 172));
                    c.Box(Surf.Paint, Tyre, s * (hw - 0.11f), 0f, wz, 0.2f, 0.3f, 0.3f, false);
                }
                float fx = s * hw * 0.62f, ry = belt - 0.2f;
                c.Slab(new Face(L(fx - 0.17f, 0f, hl - 0.03f), Vector3.right, Vector3.forward), 0.17f, belt - 0.46f, 0.34f, 0.12f, 0.05f, Surf.Paint, C(226, 232, 236));
                c.Slab(new Face(L(s * hw * 0.68f - 0.13f, 0f, -hl + 0.02f), Vector3.right, Vector3.back), 0.13f, ry - 0.08f, 0.26f, 0.15f, 0.05f, Surf.Paint, C(150, 24, 22));
                c.Box(Surf.Paint, paint, s * (hw + 0.07f), belt, g3 - 0.35f, 0.16f, 0.13f, 0.1f, true);   // door mirror
                c.Box(Surf.Paint, C(30, 32, 34), s * (hw + 0.002f), belt - 0.42f, g1 + (g3 - g1) * 0.45f, 0.006f, 0.4f, 0.012f, false);   // door gap
            }
            foreach (int e in new[] { -1, 1 })
            {
                var f = new Face(L(-0.26f, 0f, e * hl), Vector3.right, L(0f, 0f, e));
                c.Slab(f, 0.26f, 0.42f + lift, 0.52f, 0.11f, 0.025f, Surf.Paint, White);
                if (e > 0) c.Slab(f, 0.26f, 0.27f + lift, 1.1f, 0.13f, 0.012f, Surf.Paint, C(28, 30, 32));
            }
        }

        void Cabin(float hw, float belt, float roof, float g0, float g1, float g2, float g3, Color paint)
        {
            float b = hw * 0.9f, t = hw * 0.72f, y = belt - 0.03f; const float p = 0.012f;
            Vector3 A(float x, float h, float z) { return L(x, h, z); }
            void Four(Color c, Vector3 o, Vector3 q, Vector3 r, Vector3 s, Vector3 n) { Tri(Surf.Paint, c, o, q, r, n); Tri(Surf.Paint, c, o, r, s, n); }
            Four(Glass, A(-b, y, g3), A(b, y, g3), A(t, roof, g2), A(-t, roof, g2), L(0f, 1f, 1f)); Four(Glass, A(-b, y, g0), A(b, y, g0), A(t, roof, g1), A(-t, roof, g1), L(0f, 1f, -1f));
            Four(paint, A(-t, roof, g1), A(t, roof, g1), A(t, roof, g2), A(-t, roof, g2), Vector3.up);
            foreach (int s in new[] { -1, 1 })
            {
                Vector3 n = L(s, 0.3f, 0f);
                Four(Glass, A(s * b, y, g0), A(s * b, y, g3), A(s * t, roof, g2), A(s * t, roof, g1), n);
                if (!detail) continue;
                float x1 = s * (b + p), x2 = s * (t + p), m = (g1 + g3) * 0.5f - 0.15f;
                Four(paint, A(x1, y, m - 0.05f), A(x1, y, m + 0.05f), A(x2, roof, m + 0.05f), A(x2, roof, m - 0.05f), n);                                   // the post between the doors
                Four(paint, A(x1, y, g3 - 0.02f), A(x1, y, g3 - 0.14f), A(x2, roof, g2 - 0.1f), A(x2, roof, g2), n); Four(paint, A(x1, y, g0), A(x1, y, g0 + 0.3f), A(x2, roof, g1 + 0.16f), A(x2, roof, g1), n);
                float k = 0.9f; Four(paint, A(Mathf.Lerp(x1, x2, k), Mathf.Lerp(y, roof, k), g1 - 0.05f), A(Mathf.Lerp(x1, x2, k), Mathf.Lerp(y, roof, k), g2 + 0.07f), A(x2, roof + p, g2), A(x2, roof + p, g1), n);
            }
        }

        void Disc(Vector3 at, int s, float r, Color c)
        {
            const int n = 12; Vector3 first = at + L(0f, 0f, r), last = first;
            for (int k = 1; k < n; k++) { float a = k * 2f * Mathf.PI / n; Vector3 q = at + L(0f, Mathf.Sin(a) * r, Mathf.Cos(a) * r); if (k > 1) Tri(Surf.Paint, c, first, last, q, L(s, 0f, 0f)); last = q; }
        }

        /// <summary>A skin over cross-sections with soft shading. Each ring runs from one side over the top to the other; mid is
        /// the height of the middle, to tell out from in.</summary>
        void Loft(Surf s, Color c, Vector3[][] rings, float mid)
        {
            var p = mesh.Of(s); int i0 = p.V.Count, m = rings[0].Length;
            for (int k = 0; k < rings.Length; k++) for (int j = 0; j < m; j++)
            {
                Vector3 v = rings[k][j], a = rings[Mathf.Min(k + 1, rings.Length - 1)][j] - rings[Mathf.Max(k - 1, 0)][j], b = rings[k][Mathf.Min(j + 1, m - 1)] - rings[k][Mathf.Max(j - 1, 0)];
                Vector3 n = Vector3.Cross(a, b).normalized; if (Vector3.Dot(n, L(v.x, v.y - mid, 0f)) < 0f) n = -n;
                p.V.Add(origin + Turn(v)); p.N.Add(Turn(n)); p.T.Add(new Vector4(ax.x, ax.y, ax.z, -1f)); p.C.Add(c); p.UV.Add(Vector2.zero);
            }
            for (int k = 0; k + 1 < rings.Length; k++) for (int j = 0; j + 1 < m; j++)
            {
                int a = k * m + j; Vector3 o = rings[k][j], u = rings[k][j + 1] - o, r = rings[k + 1][j] - o, at = (rings[k][j] + rings[k + 1][j + 1]) * 0.5f;
                bool flip = Vector3.Dot(Vector3.Cross(u, r), L(at.x, at.y - mid, 0f)) < 0f; int q = i0 + a, q1 = q + 1, qm = q + m, qm1 = qm + 1;
                if (flip) { p.I.Add(q); p.I.Add(qm1); p.I.Add(q1); p.I.Add(q); p.I.Add(qm); p.I.Add(qm1); } else { p.I.Add(q); p.I.Add(q1); p.I.Add(qm1); p.I.Add(q); p.I.Add(qm1); p.I.Add(qm); }
            }
        }
    }
}
