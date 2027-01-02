// Swedish houses, built in code from a lot and a seed (Kirill, 2026-12-23: "way more Swedish typed houses ... actually
// really more realistic"). Eight kinds, each one a building type you meet in a real Swedish town:
//
//   Stone      stenstad: plastered block of 4-6 floors, 1880-1920, shops at street level, dormers in a sheet-metal roof
//   Governor   landshovdingehus: one floor of brick, two of wood on top of it (Gothenburg)
//   Folkhem    1940s block of 3 floors: pale plaster, balconies, low roof of red tiles
//   TownWood   trastad: wooden houses wall to wall, eaves to the street (Eksjo, Hjo, Nora)
//   Cottage    falu red with white corners and a porch
//   Villa      turn of the century: two floors, a gable to the street, a glazed veranda
//   Barn, Shed falu red outbuildings
//
// One code path draws both versions of a house. Detail = true: openings cut in the walls, window frames, casings,
// gutters, about 600-2,500 triangles. Detail = false: flat walls and a picture of each window, for further away.
// Nothing here touches the simulation: the caller registers the footprint (TownDressing.Houses.cs).
using System.Collections.Generic;
using UnityEngine;

namespace DriveSim.Game
{
    public enum HouseKind { Stone, Governor, Folkhem, TownWood, Cottage, Villa, Barn, Shed, Office, Lamell, Tower, Church, CarPark, Plaza }

    /// <summary>What a triangle is made of. One material each, whatever the colour (that is in the vertices).</summary>
    public enum Surf { Panel, Plaster, Brick, Tile, Metal, Stone, Window, Shop, Hedge, Bark, Leaf, Street, Glow, Paint }

    /// <summary>Triangles by surface, ready to become one mesh per surface.</summary>
    public sealed class HouseMesh
    {
        public sealed class Part
        {
            public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
            public readonly List<Vector4> T = new List<Vector4>();
            public readonly List<Vector2> UV = new List<Vector2>();
            public readonly List<Color32> C = new List<Color32>();
            public readonly List<int> I = new List<int>();
        }
        public static readonly int Surfaces = System.Enum.GetValues(typeof(Surf)).Length;
        public readonly Part[] Parts = new Part[Surfaces];
        public Part Of(Surf s) { return Parts[(int)s] ?? (Parts[(int)s] = new Part()); }
    }

    public sealed partial class SwedishHouse
    {
        // ---- LOOK: the Visual lane may change anything between here and END LOOK. Rules: docs/agents/figures.md
        static Color C(int r, int g, int b) { return new Color(r / 255f, g / 255f, b / 255f); }
        public static readonly Color FaluRed = C(131, 52, 42);
        static readonly Color White = C(240, 238, 230), Black = C(52, 54, 57), Granite = C(168, 166, 162), Zinc = C(140, 146, 150);
        static readonly Color[] StonePlaster = { C(226, 190, 118), C(235, 214, 160), C(214, 158, 122), C(196, 201, 178), C(222, 217, 204), C(205, 172, 140), C(188, 128, 96), C(232, 200, 176) };
        static readonly Color[] FolkhemPlaster = { C(238, 222, 176), C(226, 205, 160), C(214, 220, 200), C(236, 210, 186), C(232, 230, 220) };
        static readonly Color[] WoodPaint = { C(232, 205, 132), C(131, 52, 42), C(236, 233, 222), C(176, 190, 180), C(214, 176, 112), C(170, 184, 196), C(240, 222, 168) };
        static readonly Color[] VillaPaint = { C(238, 214, 142), C(240, 237, 226), C(131, 52, 42), C(182, 196, 200), C(196, 206, 184) };
        static readonly Color[] TileReds = { C(206, 112, 78), C(190, 98, 70), C(214, 126, 92) };
        static readonly Color TileBlack = C(92, 92, 96);
        static readonly Color[] RoofMetal = { C(62, 64, 68), C(62, 64, 68), C(122, 58, 46), C(104, 140, 122) };
        static readonly Color[] Doors = { C(46, 74, 62), C(96, 58, 36), C(52, 72, 96), C(110, 40, 34), C(70, 48, 36) };
        static readonly Color[] FrameColours = { C(240, 238, 230), C(240, 238, 230), C(74, 52, 40), C(52, 78, 66) };
        static readonly Color[] BalconyFronts = { C(226, 226, 220), C(98, 138, 146), C(206, 150, 84), C(126, 152, 118) };
        static readonly Color[] Awnings = { C(150, 40, 40), C(36, 76, 62), C(44, 62, 96), C(222, 214, 196) };
        // ---- END LOOK

        // Metres one repeat of each surface's picture covers.
        static readonly float[] TileM = { 2.0f, 3.0f, 1.4f, 3.0f, 2.4f, 1.9f, 1f, 1f, 1.6f, 1f, 1f, 1f, 1f, 1f };

        readonly HouseMesh mesh; readonly bool detail;
        readonly Vector3 origin, ax, az;
        System.Random rng;
        float eave = -1f;                     // where the walls meet the roof: the strip under it is shaded
        const float EaveStrip = 0.42f;
        float shade0 = 1f, shade1 = 1f;       // daylight reaching the lower and upper edge of the next quads (vertex alpha)
        /// <summary>Total height of the house drawn last, to the ridge.</summary>
        public float Height { get; private set; }

        /// <summary>centre: the middle of the footprint on the ground. toRoad: unit vector, the way the front looks.</summary>
        SwedishHouse(HouseMesh mesh, bool detail, Vector3 centre, Vector3 toRoad, int seed)
        {
            this.mesh = mesh; this.detail = detail; origin = centre; az = toRoad; ax = Vector3.Cross(Vector3.up, toRoad); rng = new System.Random(seed);
        }

        /// <summary>Draw one house, w metres along the street and d deep. The same arguments always give the same house,
        /// so the near and the far version match. freeEnds: nothing built against those ends, so they get windows
        /// (bit 1 the left end seen from inside, bit 2 the right).</summary>
        public static float Draw(HouseMesh mesh, bool detail, HouseKind kind, Vector3 centre, Vector3 toRoad, float w, float d, int seed, int freeEnds)
        {
            var h = new SwedishHouse(mesh, detail, centre, toRoad, seed);
            switch (kind)
            {
                case HouseKind.Stone: h.StoneBlock(w, d, freeEnds); break;
                case HouseKind.Governor: h.Governor(w, d, freeEnds); break;
                case HouseKind.Folkhem: h.Folkhem(w, d, freeEnds); break;
                case HouseKind.TownWood: h.TownWood(w, d, freeEnds); break;
                case HouseKind.Cottage: h.Cottage(w, d); break;
                case HouseKind.Villa: h.VillaHouse(w, d); break;
                case HouseKind.Barn: h.BarnHouse(w, d); break;
                case HouseKind.Office: h.Office(w, d, freeEnds); break;
                case HouseKind.Lamell: h.Lamell(w, d); break;
                case HouseKind.Tower: h.PointBlock(w, d); break;
                case HouseKind.Church: h.ChurchHouse(w, d); break;
                case HouseKind.CarPark: h.CarParkGround(w, d); break;
                case HouseKind.Plaza: h.PlazaGround(w, d, seed); break;
                default: h.ShedHouse(w, d); break;
            }
            if (kind < HouseKind.Cottage || kind == HouseKind.Office) for (int e = 0; e < 2; e++) if ((freeEnds & (1 << e)) == 0) h.Seal((e == 0 ? -1f : 1f) * w * 0.5f);
            return h.Height;
        }

        /// <summary>Two houses in a row stand 2 cm apart, and the sun drew that gap as a bright line across the street. A
        /// strip inside the joint, up to the ridge, closes it.</summary>
        void Seal(float x)
        {
            foreach (int s in new[] { -1, 1 }) QuadOut(Surf.Plaster, C(120, 116, 110), L(x - (x < 0f ? 0.04f : 0.2f), 0f, 0f), L(0.24f, 0f, 0f), L(0f, Height - 0.25f, 0f), L(0f, 0f, s));
        }

        // ---- the kinds

        void StoneBlock(float w, float d, int free)
        {
            bool brick = Chance(0.16f);
            int floors = 4 + rng.Next(3);
            const float ground = 3.9f; float fh = 3.15f + Rand() * 0.25f, top = ground + (floors - 1) * fh + 0.35f;
            Color wall = brick ? C(196, 150, 132) : Pick(StonePlaster), pale = Color.Lerp(wall, White, 0.55f), frame = Pick(FrameColours);
            Color baseCol = Chance(0.5f) ? Granite : Color.Lerp(wall, C(120, 112, 104), 0.35f);
            Surf wallS = brick ? Surf.Brick : Surf.Plaster, baseS = baseCol == Granite ? Surf.Stone : Surf.Plaster;
            eave = top; bool shops = Chance(0.7f), balconies = Chance(0.4f);
            float[] xs = Bays(w, 2.35f + Rand() * 0.35f); int n = xs.Length, door = shops ? n / 2 : rng.Next(n), balcony = n >= 5 ? (Chance(0.5f) ? n / 2 : 1) : n / 2;
            var win = new Win { W = 1.12f, H = 1.75f, Recess = 0.16f, Frame = frame, Casing = pale, Style = brick ? 0 : 1, Cross = true };
            var street = Front(w, d);

            // Street level: shop windows or plain ones, a door, a string course above.
            var open = new List<Hole>(); float bay = w / n, shopW = Mathf.Min(bay - 0.42f, 2.3f);
            for (int k = 0; k < n; k++)
                if (k == door) open.Add(new Hole { X = xs[k], Y = 0.12f, W = 1.35f, H = 2.95f, Kind = 1 });
                else if (shops) open.Add(new Hole { X = xs[k], Y = 0.62f, W = shopW, H = 2.3f, Kind = 2 });
                else open.Add(new Hole { X = xs[k], Y = 1.25f, W = 1.12f, H = 1.75f, Kind = 0 });
            Color door_ = Pick(Doors);
            WallWith(street, baseS, baseCol, 0f, w, 0f, ground, open, win, door_);
            if (shops)
            {
                int name = rng.Next(8), other = (name + 1 + rng.Next(7)) % 8; Color awn = Pick(Awnings); bool awning = Chance(0.45f);
                ShopSide(street, xs, 0, door - 1, bay, name, awning, awn);
                ShopSide(street, xs, door + 1, n - 1, bay, other, awning && Chance(0.5f), awn);
            }
            Band(street, w, ground - 0.16f, 0.22f, 0.12f, Surf.Plaster, pale);

            // The floors above: every window in line with the one below.
            for (int f = 1; f < floors; f++)
            {
                float y0 = ground + (f - 1) * fh, y1 = f == floors - 1 ? top : y0 + fh;
                open = new List<Hole>();
                for (int k = 0; k < n; k++)
                {
                    bool out_ = balconies && k == balcony && f < floors - 1;
                    open.Add(new Hole { X = xs[k], Y = y0 + (out_ ? 0.15f : 0.8f), W = 1.12f, H = out_ ? 2.4f : 1.75f });
                    if (out_) Balcony(street, xs[k], y0 + 0.1f, 2.3f, 0.95f, null);
                }
                WallWith(street, wallS, wall, 0f, w, y0, y1, open, win, door_);
            }
            if (!brick) Band(street, w, ground + fh * (floors - 2) - 0.05f, 0.14f, 0.07f, Surf.Plaster, pale);
            Band(street, w, top - 0.42f, 0.2f, 0.16f, Surf.Plaster, pale); Band(street, w, top - 0.22f, 0.24f, 0.38f, Surf.Plaster, pale);
            if (detail) for (int side = 0; side < 2; side++) Pipe(street, side == 0 ? 0.12f : w - 0.12f, 0.1f, top - 0.3f, 0.1f);

            BackAndEnds(w, d, 0f, top, wallS, wall, floors, fh, ground, xs, win, free);
            Mansard(w, d, top, Pick(RoofMetal), wallS, Color.Lerp(wall, Granite, 0.25f), xs, frame);
        }

        void Governor(float w, float d, int free)
        {
            float ground = 3.3f + Rand() * 0.5f, fh = 2.75f + Rand() * 0.3f, top = ground + 2 * fh + 0.25f;
            eave = top; bool brick = Chance(0.6f), shops = Chance(0.35f);
            Color wood = Pick(WoodPaint), stone = brick ? C(216, 190, 176) : Pick(StonePlaster);
            float[] xs = Bays(w, 2.5f + Rand() * 0.3f); int n = xs.Length, door = n / 2;
            var win = new Win { W = 1.15f, H = 1.55f, Recess = 0.12f, Frame = White, Casing = Color.Lerp(stone, White, 0.5f), Style = brick ? 0 : 1, Cross = true };
            var street = Front(w, d); Color dc = Pick(Doors);
            var open = new List<Hole>();
            for (int k = 0; k < n; k++)
                open.Add(k == door ? new Hole { X = xs[k], Y = 0.1f, W = 1.4f, H = 2.7f, Kind = 1 }
                    : shops ? new Hole { X = xs[k], Y = 0.6f, W = Mathf.Min(w / n - 0.45f, 2.1f), H = 2.05f, Kind = 2 }
                    : new Hole { X = xs[k], Y = 1.15f, W = 1.15f, H = 1.55f });
            WallWith(street, brick ? Surf.Brick : Surf.Plaster, stone, 0f, w, 0f, ground, open, win, dc);
            if (shops) ShopSide(street, xs, 0, door - 1, w / n, rng.Next(8), false, White, 2.72f);
            Plinth(w, d, 0.45f);
            var up = new Win { W = 1.1f, H = 1.5f, Recess = 0.03f, Frame = White, Casing = wood == White ? C(120, 140, 130) : White, Style = 2, Cross = true };
            var woodFront = street.Out(0.10f);   // the wooden floors stand a little proud of the stone one
            for (int f = 0; f < 2; f++)
            {
                open = new List<Hole>(); float y0 = ground + f * fh;
                for (int k = 0; k < n; k++) open.Add(new Hole { X = xs[k], Y = y0 + 0.75f, W = 1.1f, H = 1.5f });
                WallWith(woodFront, Surf.Panel, wood, 0f, w, y0, f == 1 ? top : y0 + fh, open, up, dc);
            }
            Band(street, w, ground - 0.12f, 0.2f, 0.2f, Surf.Plaster, White);
            Band(woodFront, w, ground + fh - 0.1f, 0.18f, 0.05f, Surf.Plaster, White);
            if (detail)
            {
                foreach (float x in new[] { 0.09f, w - 0.09f }) Slab(woodFront, x, ground, 0.18f, fh * 2, 0.04f, Surf.Plaster, White);
                Pipe(woodFront, 0.3f, 0.1f, top - 0.1f, 0.09f);
            }
            BackAndEnds(w, d, 0f, top, Surf.Panel, wood, 3, fh, ground, xs, up, free);
            GableRoof(0f, 0f, w, d + 0.2f, top, 33f, true, free != 0 ? 0.3f : 0f, 0.45f, Surf.Tile, Pick(TileReds), Surf.Panel, wood, White);
            Chimneys(w, d, top, 33f, 1 + rng.Next(2));
        }

        void Folkhem(float w, float d, int free)
        {
            const float ground = 3.1f, fh = 2.8f, plinth = 0.7f; float top = ground + 2 * fh + 0.3f; eave = top;
            Color wall = Pick(FolkhemPlaster), dc = Pick(Doors), front = Pick(BalconyFronts);
            float[] xs = Bays(w, 3.0f); int n = xs.Length, stairs = n / 2;
            var win = new Win { W = 1.6f, H = 1.3f, Recess = 0.10f, Frame = White, Casing = Color.Lerp(wall, White, 0.6f), Style = 1, Panes = 2 };
            var street = Front(w, d);
            for (int f = 0; f < 3; f++)
            {
                float y0 = f == 0 ? 0f : ground + (f - 1) * fh, y1 = f == 2 ? top : ground + f * fh, sill = f == 0 ? 1.45f : y0 + 0.95f;
                var open = new List<Hole>();
                for (int k = 0; k < n; k++)
                {
                    bool balcony = f > 0 && n >= 4 && (k == 0 || k == n - 1);
                    if (k == stairs) open.Add(f == 0 ? new Hole { X = xs[k], Y = 0.12f, W = 1.35f, H = 2.4f, Kind = 1 } : new Hole { X = xs[k], Y = y0 - 0.35f, W = 0.95f, H = 1.4f });
                    else open.Add(new Hole { X = xs[k], Y = balcony ? y0 + 0.15f : sill, W = balcony ? 1.9f : 1.6f, H = balcony ? 2.1f : 1.3f });
                    if (balcony) Balcony(street, xs[k], y0 + 0.05f, 2.7f, 1.15f, front);
                }
                WallWith(street, Surf.Plaster, wall, 0f, w, y0, y1, open, win, dc);
            }
            Plinth(w, d, plinth);
            if (detail) { Slab(street, xs[stairs], 2.75f, 2.1f, 0.12f, 0.85f, Surf.Plaster, White); Pipe(street, 0.25f, 0.1f, top - 0.1f, 0.09f); Pipe(street, w - 0.25f, 0.1f, top - 0.1f, 0.09f); }
            BackAndEnds(w, d, 0f, top, Surf.Plaster, wall, 3, fh, ground, xs, win, free);
            GableRoof(0f, 0f, w, d, top, 27f, true, free != 0 ? 0.35f : 0f, 0.5f, Surf.Tile, Pick(TileReds), Surf.Plaster, wall, White);
            Chimneys(w, d, top, 27f, 1 + rng.Next(2));
        }

        void TownWood(float w, float d, int free)
        {
            bool two = Chance(0.65f); float ground = 3.05f, fh = 2.75f, top = two ? ground + fh + 0.2f : ground + 0.55f, pitch = two ? 34f : 43f; eave = top;
            Color wood = Pick(WoodPaint), trim = wood.r > 0.9f && wood.b > 0.8f ? C(128, 150, 138) : White, dc = Pick(Doors);
            float[] xs = Bays(w, 2.35f + Rand() * 0.35f); int n = xs.Length, door = rng.Next(n); bool shop = Chance(0.3f);
            var win = new Win { W = 1.05f, H = 1.45f, Recess = 0.03f, Frame = White, Casing = trim, Style = 2, Cross = Chance(0.6f), Bars = 2 };
            var street = Front(w, d);
            var open = new List<Hole>();
            for (int k = 0; k < n; k++)
                open.Add(k == door ? new Hole { X = xs[k], Y = 0.35f, W = 1.1f, H = 2.35f, Kind = 1 }
                    : shop ? new Hole { X = xs[k], Y = 0.85f, W = Mathf.Min(w / n - 0.5f, 1.8f), H = 1.75f, Kind = 2 } : new Hole { X = xs[k], Y = 1.1f, W = 1.05f, H = 1.45f });
            WallWith(street, Surf.Panel, wood, 0f, w, 0f, two ? ground : top, open, win, dc);
            if (two)
            {
                open = new List<Hole>();
                for (int k = 0; k < n; k++) open.Add(new Hole { X = xs[k], Y = ground + 0.75f, W = 1.05f, H = 1.35f });
                WallWith(street, Surf.Panel, wood, 0f, w, ground, top, open, win, dc);
                Band(street, w, ground - 0.08f, 0.2f, 0.05f, Surf.Plaster, trim);
            }
            Plinth(w, d, 0.38f);
            if (detail)
            {
                foreach (float x in new[] { 0.09f, w - 0.09f }) Slab(street, x, 0.38f, 0.18f, top - 0.38f, 0.045f, Surf.Plaster, trim);
                Slab(street, xs[door], 0f, 1.5f, 0.18f, 0.5f, Surf.Stone, Granite); Slab(street, xs[door], 0.18f, 1.3f, 0.17f, 0.28f, Surf.Stone, Granite);
                Pipe(street, 0.32f, 0.1f, top - 0.1f, 0.08f);
                if (shop) Slab(street, w * 0.5f, 2.62f, Mathf.Min(3.2f, w * 0.4f), 0.4f, 0.09f, Surf.Shop, White, rng.Next(8));
            }
            BackAndEnds(w, d, 0f, top, Surf.Panel, wood, two ? 2 : 1, fh, ground, xs, win, free);
            Color roof = Chance(0.85f) ? Pick(TileReds) : TileBlack;
            GableRoof(0f, 0f, w, d, top, pitch, true, free != 0 ? 0.3f : 0f, 0.4f, Surf.Tile, roof, Surf.Panel, wood, trim);
            if (!two) for (int k = 0; k < Mathf.Max(1, n / 3); k++) Dormer(w * (k + 1) / (Mathf.Max(1, n / 3) + 1) - w * 0.5f, d, top, pitch, 1.5f, Surf.Panel, wood, trim, Surf.Tile, roof);
            Chimneys(w, d, top, pitch, 1 + rng.Next(2));
        }

        void Cottage(float w, float d)
        {
            const float top = 3.25f, pitch = 42f; Color dc = Pick(Doors), roof = Chance(0.75f) ? Pick(TileReds) : TileBlack;
            var win = new Win { W = 1.15f, H = 1.25f, Recess = 0.03f, Frame = White, Casing = White, Style = 2, Panes = 2, Bars = 2 };
            FreeStanding(w, d, 1, top, 2.7f, Surf.Panel, FaluRed, White, win, dc, true);
            GableRoof(0f, 0f, w, d, top, pitch, true, 0.4f, 0.45f, Surf.Tile, roof, Surf.Panel, FaluRed, White, win);
            Porch(0f, d * 0.5f, 2.3f, 1.5f, 2.55f, FaluRed, roof, dc, Chance(0.5f));
            if (Chance(0.5f)) { Dormer(-w * 0.3f, d, top, pitch, 1.5f, Surf.Panel, FaluRed, White, Surf.Tile, roof); Dormer(w * 0.3f, d, top, pitch, 1.5f, Surf.Panel, FaluRed, White, Surf.Tile, roof); }
            Chimneys(w, d, top, pitch, 1);
        }

        void VillaHouse(float w, float d)
        {
            const float fh = 2.8f, top = 6.0f, pitch = 36f; Color wood = Pick(VillaPaint), dc = Pick(Doors);
            Color trim = wood.r > 0.9f && wood.b > 0.8f ? C(116, 138, 128) : White, roof = Chance(0.7f) ? Pick(TileReds) : TileBlack;
            var win = new Win { W = 1.1f, H = 1.45f, Recess = 0.03f, Frame = White, Casing = trim, Style = 2, Cross = true };
            FreeStanding(w, d, 2, top, fh, Surf.Panel, wood, trim, win, dc, true);
            GableRoof(0f, 0f, w, d, top, pitch, true, 0.45f, 0.5f, Surf.Tile, roof, Surf.Panel, wood, trim, win);
            eave = -1f;
            // Frontespis: the middle of the front carries on up into a gable of its own.
            float gw = Mathf.Min(4.0f, w * 0.42f), rise = Mathf.Tan(pitch * Mathf.Deg2Rad) * d * 0.5f;
            float gTop = top + rise * 0.42f, gRise = gw * 0.5f * Mathf.Tan(40f * Mathf.Deg2Rad), deep = d * 0.5f;
            var face = new Face(L(-gw * 0.5f, 0f, d * 0.5f + 0.12f), Vector3.right, Vector3.forward);
            WallWith(face, Surf.Panel, wood, 0f, gw, fh + 0.2f, top - 0.3f, new List<Hole> { new Hole { X = gw * 0.5f, Y = fh + 1.0f, W = 1.1f, H = 1.45f } }, win, dc);
            WallWith(face, Surf.Panel, wood, 0f, gw, top - 0.3f, gTop, new List<Hole> { new Hole { X = gw * 0.5f, Y = top - 0.05f, W = 0.95f, H = gTop - top - 0.15f } }, win, dc);
            if (detail) foreach (float x in new[] { 0.08f, gw - 0.08f }) Slab(face, x, fh + 0.2f, 0.16f, gTop - fh - 0.2f, 0.045f, Surf.Plaster, trim);
            GableRoof(0f, d * 0.5f + 0.12f - deep * 0.5f, deep, gw, gTop, 40f, false, 0.35f, 0.3f, Surf.Tile, roof, Surf.Panel, wood, trim);
            foreach (int s in new[] { -1, 1 }) QuadOut(Surf.Panel, wood, L(s * gw * 0.5f, top - 0.4f, d * 0.5f + 0.12f), new Vector3(0, 0, -deep * 0.6f), new Vector3(0, gTop - top + 0.4f, 0), new Vector3(s, 0, 0));
            Porch(0f, d * 0.5f + 0.12f, gw * 0.85f, 1.9f, 2.65f, wood, roof, dc, true);
            Chimneys(w, d, top, pitch, 1 + rng.Next(2));
            Height = Mathf.Max(Height, gTop + gRise);
        }

        void BarnHouse(float w, float d)
        {
            const float top = 4.4f, pitch = 38f;
            var win = new Win { W = 0.9f, H = 0.8f, Recess = 0.03f, Frame = White, Casing = White, Style = 2, Bars = 2 };
            Color roof = Chance(0.5f) ? Pick(TileReds) : C(122, 58, 46);
            FreeStanding(w, d, 1, top, 3f, Surf.Panel, FaluRed, White, win, FaluRed, false);
            var front = Front(w, d);
            Slab(front, w * 0.5f, 0.3f, 3.4f, 3.3f, 0.06f, Surf.Panel, C(104, 42, 34));
            if (detail) { foreach (float x in new[] { -1.72f, 0f, 1.72f }) Slab(front, w * 0.5f + x, 0.3f, 0.14f, 3.3f, 0.1f, Surf.Plaster, White); Slab(front, w * 0.5f, 3.55f, 3.58f, 0.14f, 0.1f, Surf.Plaster, White); }
            GableRoof(0f, 0f, w, d, top, pitch, true, 0.4f, 0.4f, roof.g < 0.25f ? Surf.Metal : Surf.Tile, roof, Surf.Panel, FaluRed, White);
        }

        void ShedHouse(float w, float d)
        {
            const float top = 2.35f; Color wood = Chance(0.7f) ? FaluRed : Pick(WoodPaint);
            FreeStanding(w, d, 0, top, 2.4f, Surf.Panel, wood, White, new Win(), wood, false);
            Slab(Front(w, d), w * 0.5f, 0.08f, Mathf.Min(2.5f, w - 0.6f), 2.0f, 0.05f, Surf.Panel, White);
            GableRoof(0f, 0f, d, w, top, 27f, false, 0.25f, 0.25f, Surf.Tile, Chance(0.6f) ? Pick(TileReds) : TileBlack, Surf.Panel, wood, White);
        }

        // ---- things in front of a house, used by the layout

        /// <summary>A white picket fence or a clipped hedge along the street, from a to b (world), h high.</summary>
        public static void FrontGarden(HouseMesh mesh, bool detail, Vector3 a, Vector3 b, bool hedge, float h)
        {
            Vector3 along = b - a; float len = along.magnitude; if (len < 0.3f) return; along /= len;
            var g = new SwedishHouse(mesh, detail, (a + b) * 0.5f, Vector3.Cross(along, Vector3.up), 1);
            if (hedge) { g.Box(Surf.Hedge, C(112, 140, 84), 0f, 0f, 0f, len, h, 0.7f, false); return; }
            if (!detail) { g.Box(Surf.Panel, C(214, 212, 204), 0f, 0.12f, 0f, len, h - 0.2f, 0.03f, false); return; }
            g.Box(Surf.Plaster, White, 0f, 0.25f, 0f, len, 0.08f, 0.04f, false); g.Box(Surf.Plaster, White, 0f, h - 0.25f, 0f, len, 0.08f, 0.04f, false);
            int n = Mathf.Max(2, (int)(len / 0.16f));
            for (int k = 0; k < n; k++)
            {
                float x = (k + 0.5f) / n * len - len * 0.5f;
                foreach (int s in new[] { -1, 1 }) g.QuadOut(Surf.Plaster, White, L(x - 0.045f, 0.08f, s * 0.035f), new Vector3(0.09f, 0, 0), new Vector3(0, h - 0.08f, 0), new Vector3(0, 0, s));
            }
        }

        /// <summary>A plank gate between two town houses: the way into the yard (plank med port).</summary>
        public static void YardGate(HouseMesh mesh, bool detail, Vector3 centre, Vector3 toRoad, float w, int seed)
        {
            var g = new SwedishHouse(mesh, detail, centre, toRoad, seed); Color c = g.Chance(0.5f) ? FaluRed : g.Pick(WoodPaint);
            g.Box(Surf.Panel, c, 0f, 0f, 0f, w, 2.3f, 0.12f, false); g.Box(Surf.Plaster, White, 0f, 2.3f, 0f, w, 0.1f, 0.3f, true);
            if (detail) foreach (float x in new[] { -w * 0.5f + 0.08f, 0f, w * 0.5f - 0.08f }) g.Box(Surf.Plaster, White, x, 0f, 0f, 0.14f, 2.3f, 0.18f, false);
        }

        // ---- walls and windows

        struct Hole { public float X, Y, W, H; public int Kind; }   // X = middle, Y = bottom; Kind 0 window, 1 door, 2 shop window
        sealed class Win { public float W, H, Recess; public Color Frame, Casing; public int Style, Panes = 2, Bars; public bool Cross; }   // Style 0 bare, 1 plaster surround, 2 wooden casing

        /// <summary>A wall plane: x runs along R from O, y is up, N points out of the house.</summary>
        struct Face
        {
            public Vector3 O, R, N;
            public Face(Vector3 o, Vector3 r, Vector3 n) { O = o; R = r; N = n; }
            public Vector3 At(float x, float y, float out_) { return O + R * x + Vector3.up * y + N * out_; }
            public Face Out(float m) { return new Face(O + N * m, R, N); }
        }
        static Vector3 L(float x, float y, float z) { return new Vector3(x, y, z); }
        static Face Front(float w, float d) { return new Face(L(-w * 0.5f, 0, d * 0.5f), Vector3.right, Vector3.forward); }
        static Face Back(float w, float d) { return new Face(L(-w * 0.5f, 0, -d * 0.5f), Vector3.right, Vector3.back); }
        static Face End(float w, float d, int s) { return new Face(L(s * w * 0.5f, 0, -d * 0.5f), Vector3.forward, new Vector3(s, 0, 0)); }

        static float[] Bays(float w, float spacing)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt((w - 0.4f) / spacing)); var xs = new float[n];
            for (int k = 0; k < n; k++) xs[k] = 0.2f + (w - 0.4f) * (k + 0.5f) / n;
            return xs;
        }

        void WallQuad(Face f, Surf s, Color c, float x0, float x1, float y0, float y1)
        { if (x1 - x0 > 0.005f && y1 - y0 > 0.005f) QuadOut(s, c, f.At(x0, y0, 0), f.R * (x1 - x0), Vector3.up * (y1 - y0), f.N); }

        /// <summary>A wall from x0 to x1 and y0 to y1 with holes in it (sorted along x), each filled with its window or door.</summary>
        void WallWith(Face f, Surf s, Color c, float x0, float x1, float y0, float y1, List<Hole> holes, Win win, Color door)
        {
            if (Mathf.Abs(y1 - eave) < 0.01f)
            {
                y1 -= EaveStrip; shade1 = 0.45f; WallQuad(f, s, c, x0, x1, y1, y1 + EaveStrip); shade1 = 1f;
            }
            if (!detail)
            {
                WallQuad(f, s, c, x0, x1, y0, y1);
                foreach (var h in holes) FlatHole(f, h, door);
                return;
            }
            float at = x0;
            foreach (var h in holes)
            {
                float l = h.X - h.W * 0.5f, r = h.X + h.W * 0.5f, b = Mathf.Max(y0, h.Y), t = Mathf.Min(y1, h.Y + h.H);
                WallQuad(f, s, c, at, l, y0, y1); WallQuad(f, s, c, l, r, y0, b); WallQuad(f, s, c, l, r, t, y1); at = r;
                float dep = h.Kind == 0 ? win.Recess : 0.22f;
                Color inside = c * 0.92f; inside.a = 1f; shade0 = shade1 = 0.6f;   // the reveals: the thickness of the wall
                QuadOut(s, inside, f.At(l, b, -dep), f.N * dep, Vector3.up * (t - b), f.R); QuadOut(s, inside, f.At(r, b, -dep), f.N * dep, Vector3.up * (t - b), -f.R);
                QuadOut(s, inside, f.At(l, t, -dep), f.R * (r - l), f.N * dep, Vector3.down); QuadOut(s, inside, f.At(l, b, -dep), f.R * (r - l), f.N * dep, Vector3.up);
                shade0 = shade1 = 1f;
                if (h.Kind == 0) Window(f, h, win); else if (h.Kind == 1) DoorIn(f.Out(-dep), h, door); else ShopWindow(f.Out(-dep), h);
            }
            WallQuad(f, s, c, at, x1, y0, y1);
        }

        /// <summary>The far version of a hole: one picture with frame and all.</summary>
        void FlatHole(Face f, Hole h, Color door)
        {
            if (h.Kind == 1) { WallQuad(f.Out(0.03f), Surf.Panel, door, h.X - h.W * 0.5f, h.X + h.W * 0.5f, h.Y, h.Y + h.H); return; }
            if (h.Kind == 2) { Picture(f.Out(0.03f), Surf.Shop, h.X, h.Y, h.W, h.H, ShopCell(rng.Next(4))); return; }
            const float m = 0.12f; int v = rng.Next(8);
            Picture(f.Out(0.03f), Surf.Window, h.X, h.Y - m, h.W + 2 * m, h.H + 2 * m, new Rect(v % 4 * 0.25f, 0.25f * (v / 4), 0.25f, 0.25f));
        }

        void Window(Face f, Hole h, Win w)
        {
            int v = rng.Next(8); Face g = f.Out(-w.Recess);
            const float inset = 0.012f;   // keep off the neighbouring picture when the texture is filtered
            Picture(g, Surf.Window, h.X, h.Y, h.W, h.H, new Rect(v % 4 * 0.25f + inset, 0.5f + 0.25f * (v / 4) + inset, 0.25f - 2 * inset, 0.25f - 2 * inset));
            Face p = g.Out(0.035f); float l = h.X - h.W * 0.5f, t = h.Y + h.H; const float e = 0.075f, bar = 0.028f;
            Surf s = Surf.Plaster; Color c = w.Frame;
            WallQuad(p, s, c, l, l + e, h.Y, t); WallQuad(p, s, c, l + h.W - e, l + h.W, h.Y, t);
            WallQuad(p, s, c, l + e, l + h.W - e, h.Y, h.Y + e); WallQuad(p, s, c, l + e, l + h.W - e, t - e, t);
            float cross = h.Y + h.H * 0.68f;
            for (int k = 1; k < w.Panes; k++) WallQuad(p.Out(0.004f), s, c, l + h.W * k / w.Panes - 0.05f, l + h.W * k / w.Panes + 0.05f, h.Y + e, t - e);
            if (w.Cross) WallQuad(p.Out(0.008f), s, c, l + e, l + h.W - e, cross - 0.045f, cross + 0.045f);
            float upTo = w.Cross ? cross : t;
            for (int k = 1; k <= w.Bars; k++) { float y = h.Y + (upTo - h.Y) * k / (w.Bars + 1); WallQuad(p.Out(-0.008f), s, c, l + e, l + h.W - e, y - bar * 0.5f, y + bar * 0.5f); }
            if (w.Style == 0) { Slab(f, h.X, h.Y - 0.07f, h.W + 0.12f, 0.07f, 0.07f, Surf.Metal, Zinc); return; }
            float cw = w.Style == 1 ? 0.15f : 0.12f, co = w.Style == 1 ? 0.045f : 0.035f;
            Slab(f, h.X - h.W * 0.5f - cw * 0.5f, h.Y, cw, h.H, co, s, w.Casing); Slab(f, h.X + h.W * 0.5f + cw * 0.5f, h.Y, cw, h.H, co, s, w.Casing);
            Slab(f, h.X, t, h.W + 2 * cw + 0.06f, cw * 1.25f, co + 0.025f, s, w.Casing);
            Slab(f, h.X, h.Y - 0.09f, h.W + 2 * cw + 0.04f, 0.09f, co + 0.05f, s, w.Casing);
        }

        void DoorIn(Face f, Hole h, Color c)
        {
            float light = 0.5f, dh = h.H - light, half = h.W * 0.5f;
            WallQuad(f, Surf.Panel, c, h.X - half, h.X + half, h.Y, h.Y + dh);
            Picture(f, Surf.Window, h.X, h.Y + dh, h.W, light, new Rect(0.05f, 0.80f, 0.15f, 0.06f));
            Color dark = c * 0.75f; dark.a = 1f; Face p = f.Out(0.03f);
            WallQuad(p, Surf.Plaster, c, h.X - half, h.X + half, h.Y + dh - 0.05f, h.Y + dh + 0.05f); WallQuad(p, Surf.Plaster, dark, h.X - 0.02f, h.X + 0.02f, h.Y, h.Y + dh);
            foreach (int s in new[] { -1, 1 })
            {
                float x = h.X + s * half * 0.5f, pw = half * 0.55f;
                Picture(f.Out(0.02f), Surf.Window, x, h.Y + dh * 0.5f, pw, dh * 0.4f, new Rect(0.05f, 0.80f, 0.15f, 0.12f));
                WallQuad(f.Out(0.02f), Surf.Plaster, dark, x - pw * 0.5f, x + pw * 0.5f, h.Y + 0.2f, h.Y + dh * 0.4f);
            }
            Slab(f, h.X + 0.07f, h.Y + 1.0f, 0.03f, 0.22f, 0.07f, Surf.Metal, C(200, 170, 96));
        }

        static Rect ShopCell(int v) { return new Rect(v % 2 * 0.5f, 0.5f + v / 2 * 0.25f, 0.5f, 0.25f); }

        void ShopWindow(Face f, Hole h)
        {
            Picture(f, Surf.Shop, h.X, h.Y, h.W, h.H, ShopCell(rng.Next(4)));
            Color c = C(44, 48, 50); Face p = f.Out(0.05f); float l = h.X - h.W * 0.5f, r = h.X + h.W * 0.5f, t = h.Y + h.H;
            WallQuad(p, Surf.Plaster, c, l, l + 0.07f, h.Y, t); WallQuad(p, Surf.Plaster, c, r - 0.07f, r, h.Y, t);
            WallQuad(p, Surf.Plaster, c, l, r, h.Y, h.Y + 0.09f); WallQuad(p, Surf.Plaster, c, l, r, t - 0.08f, t);
            if (h.W > 1.6f) WallQuad(p, Surf.Plaster, c, h.X - 0.03f, h.X + 0.03f, h.Y, t);
        }

        /// <summary>One shop: its sign over the windows of bays a to b, and perhaps awnings.</summary>
        void ShopSide(Face f, float[] xs, int a, int b, float bay, int name, bool awning, Color cloth, float y = 3.02f)
        {
            if (b < a) return;
            float mid = (xs[a] + xs[b]) * 0.5f, wide = Mathf.Min(3.6f, (b - a + 1) * bay - 0.5f);
            Slab(f, mid, y, wide, wide * 0.125f, 0.1f, Surf.Shop, White, name);
            if (!awning) return;
            for (int k = a; k <= b; k++)
            {
                float half = bay * 0.5f - 0.12f;   // stays over the pavement: 0.9 m out, 2.35 m up
                Vector3 hang = f.At(xs[k] - half, 2.4f, 0.9f);
                foreach (int s in new[] { -1, 1 }) QuadOut(Surf.Plaster, cloth, hang + Vector3.up * (s * 0.008f), f.R * (2 * half), Vector3.up * 0.55f - f.N * 0.9f, (Vector3.up + f.N) * s);
                QuadOut(Surf.Plaster, cloth, hang - Vector3.up * 0.16f, f.R * (2 * half), Vector3.up * 0.16f, f.N);
            }
        }

        void Balcony(Face f, float x, float y, float w, float out_, Color? panel)
        {
            Slab(f, x, y - 0.14f, w, 0.14f, out_, Surf.Plaster, C(214, 212, 206));
            Color iron = Black; Face p = f.Out(out_ - 0.03f); float l = x - w * 0.5f;
            if (panel.HasValue)
            {
                foreach (int s in new[] { -1, 1 }) QuadOut(Surf.Metal, panel.Value, p.At(l, y + 0.08f, s * 0.015f), f.R * w, Vector3.up * 0.85f, f.N * s);
                foreach (float ex in new[] { l, l + w }) foreach (int s in new[] { -1, 1 }) QuadOut(Surf.Metal, panel.Value, f.At(ex + s * 0.015f, y + 0.08f, 0), f.N * (out_ - 0.03f), Vector3.up * 0.85f, f.R * s);
                if (detail) Slab(p, x, y + 0.95f, w + 0.06f, 0.05f, 0.05f, Surf.Metal, White);
                return;
            }
            if (!detail) return;
            Slab(p, x, y + 0.95f, w, 0.05f, 0.05f, Surf.Metal, iron); Slab(p, x, y + 0.08f, w, 0.04f, 0.04f, Surf.Metal, iron);
            int n = (int)(w / 0.14f);
            for (int k = 0; k <= n; k++) foreach (int s in new[] { -1, 1 }) QuadOut(Surf.Metal, iron, p.At(l + w * k / n - 0.01f, y, 0.02f + s * 0.008f), f.R * 0.02f, Vector3.up * 0.97f, f.N * s);
            foreach (float ex in new[] { l, l + w })
            {
                foreach (int s in new[] { -1, 1 }) QuadOut(Surf.Metal, iron, f.At(ex + s * 0.008f, y + 0.95f, 0), f.N * out_, Vector3.up * 0.05f, f.R * s);
                int m = (int)(out_ / 0.14f);
                for (int k = 1; k < m; k++) foreach (int s in new[] { -1, 1 }) QuadOut(Surf.Metal, iron, f.At(ex + s * 0.008f, y, out_ * k / m - 0.01f), f.N * 0.02f, Vector3.up * 0.97f, f.R * s);
            }
        }

        /// <summary>The back, drawn plainly whatever the distance, and the ends: bare where a neighbour stands against
        /// them (a Swedish fire wall), with windows where the house stands free.</summary>
        void BackAndEnds(float w, float d, float y0, float top, Surf s, Color c, int floors, float fh, float ground, float[] xs, Win win, int free)
        {
            Face back = Back(w, d); WallQuad(back, s, c, 0f, w, y0, top);
            Color dc = Doors[0];
            for (int f = 0; f < floors; f++) for (int k = 0; k < xs.Length; k += 1)
                FlatHole(back, new Hole { X = xs[k], Y = (f == 0 ? 1.2f : ground + (f - 1) * fh + 0.8f), W = win.W, H = Mathf.Min(win.H, 1.5f) }, dc);
            foreach (int side in new[] { -1, 1 })
            {
                Face e = End(w, d, side);
                if ((free & (side < 0 ? 1 : 2)) == 0) { WallQuad(e, s, c, 0f, d, y0, top); continue; }
                for (int f = 0; f < floors; f++)
                {
                    float b = f == 0 ? y0 : ground + (f - 1) * fh, t = f == floors - 1 ? top : ground + f * fh; var open = new List<Hole>();
                    foreach (float x in new[] { d * 0.2f, d * 0.5f, d * 0.8f }) open.Add(new Hole { X = x, Y = f == 0 ? 1.2f : b + 0.8f, W = win.W, H = Mathf.Min(win.H, t - b - 1.1f) });
                    WallWith(e, s, c, 0f, d, b, t, open, win, dc);
                }
            }
        }

        /// <summary>The walls of a house with garden all round: windows on every side, white corner boards (knutar).</summary>
        void FreeStanding(float w, float d, int floors, float top, float fh, Surf s, Color c, Color trim, Win win, Color door, bool midClear)
        {
            eave = top; var faces = new[] { Front(w, d), End(w, d, -1), End(w, d, 1), Back(w, d) };
            for (int q = 0; q < 4; q++)
            {
                float len = q == 0 || q == 3 ? w : d; float[] xs = Bays(len, 2.7f);
                for (int f = 0; f < Mathf.Max(1, floors); f++)
                {
                    var open = new List<Hole>();
                    if (floors > 0) foreach (float x in xs)
                    {
                        if (q == 0 && midClear && Mathf.Abs(x - w * 0.5f) < 2.0f) continue;   // the porch or the gable is there
                        open.Add(new Hole { X = x, Y = f * fh + 1.2f, W = win.W, H = win.H });
                    }
                    WallWith(faces[q], s, c, 0f, len, f * fh, f >= floors - 1 ? top : (f + 1) * fh, open, win, door);
                }
                if (floors > 1) Band(faces[q], len, fh - 0.02f, 0.18f, 0.055f, Surf.Plaster, trim);
                Slab(faces[q], 0.08f, 0.35f, 0.2f, top - 0.35f, 0.04f, Surf.Plaster, trim); Slab(faces[q], len - 0.08f, 0.35f, 0.2f, top - 0.35f, 0.04f, Surf.Plaster, trim);
            }
            Plinth(w, d, 0.4f);
        }

        void Porch(float x, float z, float w, float deep, float h, Color wood, Color roof, Color door, bool glazed)
        {
            Box(Surf.Stone, Granite, x, 0f, z + deep * 0.5f, w + 0.1f, 0.35f, deep + 0.1f, true);
            Box(Surf.Stone, Granite, x, 0f, z + deep + 0.2f, 1.3f, 0.18f, 0.4f, true);
            var front = new Face(L(x - w * 0.5f, 0, z + deep), Vector3.right, Vector3.forward);
            var ends = new[] { new Face(L(x - w * 0.5f, 0, z), Vector3.forward, Vector3.left), new Face(L(x + w * 0.5f, 0, z), Vector3.forward, Vector3.right) };
            if (glazed)
            {
                // Glasveranda: panel to the waist, small panes above, a door in the middle.
                var pane = new Win { W = 0.8f, H = 1.25f, Recess = 0.03f, Frame = White, Casing = White, Style = 2, Bars = 3 };
                float side = (w - 1.0f) * 0.25f, pw = Mathf.Max(0.35f, (w - 1.0f) * 0.5f - 0.3f);
                WallWith(front, Surf.Panel, wood, 0f, w, 0.35f, h, new List<Hole> { new Hole { X = side, Y = 1.05f, W = pw, H = 1.25f }, new Hole { X = w * 0.5f, Y = 0.35f, W = 0.95f, H = 2.05f, Kind = 1 }, new Hole { X = w - side, Y = 1.05f, W = pw, H = 1.25f } }, pane, door);
                foreach (var e in ends) WallWith(e, Surf.Panel, wood, 0f, deep, 0.35f, h, new List<Hole> { new Hole { X = deep * 0.5f, Y = 1.05f, W = deep - 0.5f, H = 1.25f } }, pane, door);
            }
            else
            {
                foreach (int s in new[] { -1, 1 }) Box(Surf.Plaster, White, x + s * (w * 0.5f - 0.08f), 0.35f, z + deep - 0.08f, 0.13f, h - 0.35f, 0.13f, false);
                foreach (var e in ends) { Slab(e, deep * 0.5f, 1.1f, deep, 0.08f, 0.05f, Surf.Plaster, White); if (detail) for (float q = 0.12f; q < deep - 0.1f; q += 0.15f) Slab(e, q, 0.4f, 0.04f, 0.7f, 0.03f, Surf.Plaster, White); }
                WallQuad(new Face(L(x - w * 0.5f, 0, z + 0.03f), Vector3.right, Vector3.forward), Surf.Panel, door, w * 0.5f - 0.5f, w * 0.5f + 0.5f, 0.35f, 2.4f);
            }
            GableRoof(x, z + deep * 0.5f, deep, w, h, 32f, false, 0.2f, 0.2f, Surf.Tile, roof, Surf.Panel, wood, White);
        }

        // ---- roofs

        /// <summary>A pitched roof over len (along the ridge) by span. alongX: the ridge runs along the street. Draws the
        /// slopes, the gable triangles, the barge boards, the eaves and the gutters.</summary>
        void GableRoof(float cx, float cz, float len, float span, float y, float pitch, bool alongX, float overEnd, float overEave, Surf s, Color c, Surf wallS, Color wall, Color trim, Win gableWin = null)
        {
            float tan = Mathf.Tan(pitch * Mathf.Deg2Rad), rise = span * 0.5f * tan, half = span * 0.5f; const float thick = 0.16f;
            Vector3 a = alongX ? Vector3.right : Vector3.forward, b = alongX ? Vector3.forward : Vector3.right, mid = L(cx, y, cz);
            float hl = len * 0.5f + overEnd; Vector3 ridge = mid + Vector3.up * (rise + thick);
            foreach (int k in new[] { -1, 1 })
            {
                Vector3 eave = mid + b * (k * (half + overEave)) + Vector3.up * (thick - overEave * tan), slope = ridge - eave, n = (b * k * tan + Vector3.up).normalized;
                QuadOut(s, c, eave - a * hl, a * (2 * hl), slope, n);
                QuadOut(Surf.Plaster, trim, eave - a * hl - Vector3.up * thick, a * (2 * hl), slope, -n);           // boarding underneath
                QuadOut(Surf.Plaster, trim, eave - a * hl - Vector3.up * thick, a * (2 * hl), Vector3.up * thick, b * k);
                foreach (int e in new[] { -1, 1 })
                {
                    if (overEnd > 0f) QuadOut(Surf.Plaster, trim, eave + a * (e * (hl + 0.01f)) - Vector3.up * 0.24f, slope, Vector3.up * 0.26f, a * e);   // barge board
                    else QuadOut(wallS, wall, eave + a * (e * hl) - Vector3.up * thick, slope, Vector3.up * thick, a * e);   // the roof's own edge: open, it let a line of sun through to the street
                    if (overEnd > 0f && detail) QuadOut(Surf.Plaster, trim, eave + a * (e * (hl - 0.015f)) - Vector3.up * 0.24f, slope, Vector3.up * 0.26f, a * -e);
                }
                if (detail) Beam(Surf.Metal, Zinc, eave - a * hl + b * (k * 0.06f) - Vector3.up * 0.05f, a * (2 * hl), 0.12f);
            }
            if (detail) Beam(s, c, ridge - a * hl + Vector3.up * 0.02f, a * (2 * hl), 0.2f);
            foreach (int e in new[] { -1, 1 })
            {
                Vector3 g = mid + a * (e * len * 0.5f);
                Tri(wallS, wall, g - b * half, g + b * half, g + Vector3.up * rise, a * e);
                if (gableWin != null) FlatHole(new Face(g - b * half - Vector3.up * y, b, a * e), new Hole { X = half, Y = y + rise * 0.22f, W = 1.05f, H = Mathf.Min(1.3f, rise * 0.45f) }, wall);
            }
            Height = Mathf.Max(Height, y + rise + thick);
        }

        /// <summary>The stone town's roof: steep sheet metal to the street with dormers in it, nearly flat on top.</summary>
        void Mansard(float w, float d, float y, Color c, Surf wallS, Color wall, float[] xs, Color frame)
        {
            float hw = w * 0.5f, z0 = d * 0.5f, z1 = z0 - 1.25f, y1 = y + 2.5f, yr = y1 + 0.9f; bool dormers = Chance(0.75f);
            foreach (int k in new[] { -1, 1 })
            {
                QuadOut(Surf.Metal, c, L(-hw, y, k * z0), L(w, 0, 0), L(0, y1 - y, k * (z1 - z0)), L(0, 0.4f, k));
                QuadOut(Surf.Metal, c, L(-hw, y1, k * z1), L(w, 0, 0), L(0, yr - y1, -k * z1), Vector3.up);
                foreach (int e in new[] { -1, 1 })   // the end walls follow the roof
                {
                    Vector3 o = L(e, 0, 0);
                    Tri(wallS, wall, L(e * hw, y, k * z0), L(e * hw, y, 0), L(e * hw, y1, k * z1), o);
                    Tri(wallS, wall, L(e * hw, y, 0), L(e * hw, y1, 0), L(e * hw, y1, k * z1), o);
                    Tri(wallS, wall, L(e * hw, y1, k * z1), L(e * hw, y1, 0), L(e * hw, yr, 0), o);
                }
            }
            if (dormers) for (int k = xs.Length > 5 ? 1 : 0; k < xs.Length; k += 2)
            {
                float x = xs[k] - hw, dw = 1.25f, dz = z0 - 0.28f, dt = y + 2.05f;
                var f = new Face(L(x - dw * 0.5f, 0, dz), Vector3.right, Vector3.forward);
                WallWith(f, Surf.Metal, c, 0f, dw, y + 0.2f, dt, new List<Hole> { new Hole { X = dw * 0.5f, Y = y + 0.55f, W = 0.85f, H = 1.25f } }, new Win { Recess = 0.04f, Frame = frame, Casing = c, Style = 0, Panes = 2 }, c);
                foreach (int s in new[] { -1, 1 }) QuadOut(Surf.Metal, c, L(x + s * dw * 0.5f, y + 0.2f, dz), L(0, 0, -1.2f), L(0, dt - y - 0.2f, 0), L(s, 0, 0));
                Box(Surf.Metal, c, x, dt, dz - 0.5f, dw + 0.24f, 0.12f, 1.3f, true);
            }
            if (detail) Beam(Surf.Metal, Black, L(-hw, y + 0.35f, z0 - 0.02f), L(w, 0, 0), 0.05f);   // snow guard
            for (int k = 0; k < 2; k++) Chimney(w * (k == 0 ? -0.27f : 0.3f), -0.6f, yr - 0.3f, 1.3f, k == 0 ? 1.4f : 0.9f);
            Height = yr + 1f;
        }

        void Dormer(float x, float d, float y, float pitch, float w, Surf s, Color wall, Color trim, Surf roofS, Color roof)
        {
            float tan = Mathf.Tan(pitch * Mathf.Deg2Rad), z = d * 0.5f - 0.7f, foot = y + 0.7f * tan, top = foot + 1.35f, deep = 1.35f / tan + 0.6f;
            var f = new Face(L(x - w * 0.5f, 0, z), Vector3.right, Vector3.forward);
            WallWith(f, s, wall, 0f, w, foot - 0.1f, top, new List<Hole> { new Hole { X = w * 0.5f, Y = foot + 0.3f, W = 0.95f, H = 0.95f } }, new Win { Recess = 0.03f, Frame = White, Casing = trim, Style = 2 }, wall);
            foreach (int k in new[] { -1, 1 }) QuadOut(s, wall, L(x + k * w * 0.5f, foot - 0.1f, z), L(0, 0, -deep), L(0, top - foot + 0.1f, 0), L(k, 0, 0));
            GableRoof(x, z - deep * 0.5f, deep, w, top, 35f, false, 0.2f, 0.18f, roofS, roof, s, wall, trim);
        }

        void Chimneys(float w, float d, float y, float pitch, int n)
        {
            float ridge = y + d * 0.5f * Mathf.Tan(pitch * Mathf.Deg2Rad);
            for (int k = 0; k < n; k++) Chimney(n == 1 ? w * 0.18f : w * (k == 0 ? -0.26f : 0.26f), -0.35f, ridge - 0.7f, 1.7f, 0.8f);
        }

        void Chimney(float x, float z, float y, float h, float w)
        {
            Box(Surf.Brick, C(214, 186, 172), x, y, z, w, h, 0.6f, false);
            Box(Surf.Metal, Black, x, y + h, z, w + 0.12f, 0.1f, 0.72f, true);
        }

        // ---- shapes, in the house's own frame: x along the street, y up, z towards the road

        void Plinth(float w, float d, float h) { Box(Surf.Stone, Granite, 0f, 0f, 0f, w + 0.06f, h, d + 0.06f, false); }
        void Band(Face f, float w, float y, float h, float out_, Surf s, Color c) { Slab(f, w * 0.5f, y, w, h, out_, s, c); }
        void Pipe(Face f, float x, float y0, float y1, float t) { Slab(f, x, y0, t, y1 - y0, t + 0.03f, Surf.Metal, Zinc); }

        /// <summary>Something flat on a wall: front, sides, top and underside. sign: the picture of that shop sign.</summary>
        void Slab(Face f, float x, float y, float w, float h, float out_, Surf s, Color c, int sign = -1)
        {
            float l = x - w * 0.5f; Vector3 n = f.N * out_, r = f.R * w, u = Vector3.up * h, o = f.At(l, y, 0);
            if (sign >= 0) { Picture(f.Out(out_), Surf.Shop, x, y, w, h, new Rect(sign % 2 * 0.5f, sign / 2 * 0.125f, 0.5f, 0.125f)); s = Surf.Plaster; c = C(48, 50, 54); }
            else QuadOut(s, c, o + n, r, u, f.N);
            if (!detail && out_ < 0.2f) return;
            QuadOut(s, c, o, n, u, -f.R); QuadOut(s, c, o + r, n, u, f.R);
            QuadOut(s, c, o + u, r, n, Vector3.up); QuadOut(s, c, o, r, n, Vector3.down);
        }

        void Box(Surf s, Color c, float x, float y, float z, float w, float h, float d, bool under)
        {
            Vector3 o = L(x - w * 0.5f, y, z - d * 0.5f), X = L(w, 0, 0), Y = L(0, h, 0), Z = L(0, 0, d);
            QuadOut(s, c, o, X, Y, Vector3.back); QuadOut(s, c, o + Z, X, Y, Vector3.forward);
            QuadOut(s, c, o, Z, Y, Vector3.left); QuadOut(s, c, o + X, Z, Y, Vector3.right);
            QuadOut(s, c, o + Y, X, Z, Vector3.up); if (under) QuadOut(s, c, o, X, Z, Vector3.down);
        }

        /// <summary>A square bar from o along v, t thick, standing on its line.</summary>
        void Beam(Surf s, Color c, Vector3 o, Vector3 v, float t)
        {
            Vector3 side = Vector3.Cross(Vector3.up, v).normalized * t, u = Vector3.up * t; o -= side * 0.5f;
            QuadOut(s, c, o, v, u, -side); QuadOut(s, c, o + side, v, u, side); QuadOut(s, c, o + u, v, side, Vector3.up); QuadOut(s, c, o, v, side, Vector3.down);
        }

        // ---- triangles

        /// <summary>A parallelogram with one side r and one side u, facing out_. The picture repeats every TileM metres and
        /// carries on across neighbouring pieces, because it is laid out from the house's own frame.</summary>
        void QuadOut(Surf s, Color c, Vector3 o, Vector3 r, Vector3 u, Vector3 out_)
        {
            if (Vector3.Dot(Vector3.Cross(u, r), out_) < 0f) { o += r; r = -r; }
            float t = TileM[(int)s]; Vector3 rn = r.normalized, un = (u - rn * Vector3.Dot(u, rn)).normalized;
            Vector2 at = new Vector2(Vector3.Dot(o, rn), Vector3.Dot(o, un)) / t;
            Vector2 ru = new Vector2(r.magnitude / t, 0f), uu = new Vector2(Vector3.Dot(u, rn), Vector3.Dot(u, un)) / t;
            Quad(s, c, o, r, u, at, ru, uu);
        }

        /// <summary>One cell of a picture sheet on a wall, the right way round for someone looking at it.</summary>
        void Picture(Face f, Surf s, float x, float y, float w, float h, Rect cell)
        {
            Vector3 right = Vector3.Cross(f.N, Vector3.up);   // the onlooker's right
            // The blue of a window's vertices tells TownHouse.shader if somebody is at home in the evening: two in five are.
            // From where the window is, so the plain and the detailed house agree, and no random number is used up.
            Vector3 at = origin + Turn(f.At(x, y, 0)); int spot = Mathf.RoundToInt(at.x * 0.5f) * 73856093 ^ Mathf.RoundToInt(at.y * 0.5f) * 19349663 ^ Mathf.RoundToInt(at.z * 0.5f) * 83492791;
            bool home = s != Surf.Window || ((spot >> 5 ^ spot >> 13) & 0x7fffffff) % 5 < 2;
            Quad(s, home ? Color.white : new Color(1f, 1f, 0f), f.At(x, y, 0) - right * (w * 0.5f), right * w, Vector3.up * h, new Vector2(cell.x, cell.y), new Vector2(cell.width, 0), new Vector2(0, cell.height));
        }

        void Quad(Surf s, Color c, Vector3 o, Vector3 r, Vector3 u, Vector2 at, Vector2 ru, Vector2 uu)
        {
            var p = mesh.Of(s); int i = p.V.Count; Vector3 n = Turn(Vector3.Cross(u, r).normalized), tan = Turn(r.normalized); Color32 low = c, high = c;
            low.a = (byte)(255f * shade0); high.a = (byte)(255f * shade1);
            p.V.Add(origin + Turn(o)); p.V.Add(origin + Turn(o + u)); p.V.Add(origin + Turn(o + u + r)); p.V.Add(origin + Turn(o + r));
            p.UV.Add(at); p.UV.Add(at + uu); p.UV.Add(at + uu + ru); p.UV.Add(at + ru);
            for (int k = 0; k < 4; k++) { p.N.Add(n); p.T.Add(new Vector4(tan.x, tan.y, tan.z, -1f)); p.C.Add(k == 1 || k == 2 ? high : low); }
            p.I.Add(i); p.I.Add(i + 1); p.I.Add(i + 2); p.I.Add(i); p.I.Add(i + 2); p.I.Add(i + 3);
        }

        void Tri(Surf s, Color c, Vector3 a, Vector3 b, Vector3 d, Vector3 out_)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, d - a), out_) < 0f) { Vector3 q = b; b = d; d = q; }
            var p = mesh.Of(s); int i = p.V.Count; float t = TileM[(int)s]; Vector3 n = Vector3.Cross(b - a, d - a).normalized;
            bool flat = Mathf.Abs(n.y) > 0.98f; Vector3 r = flat ? Vector3.right : Vector3.Cross(n, Vector3.up).normalized;   // a table top has no "along the wall"
            Vector3 wn = Turn(n), wr = Turn(r);
            foreach (Vector3 v in new[] { a, b, d })
            {
                p.V.Add(origin + Turn(v)); p.N.Add(wn); p.T.Add(new Vector4(wr.x, wr.y, wr.z, -1f)); p.C.Add(c);
                p.UV.Add(new Vector2(Vector3.Dot(v, r), flat ? v.z : v.y) / t); p.I.Add(i++);
            }
        }

        Vector3 Turn(Vector3 v) { return ax * v.x + Vector3.up * v.y + az * v.z; }
        float Rand() { return (float)rng.NextDouble(); }
        bool Chance(float p) { return rng.NextDouble() < p; }
        Color Pick(Color[] a) { return a[rng.Next(a.Length)]; }
    }
}
