// The things on a Swedish pavement and in a Swedish front garden (Kirill, 2026-12-23: "work on the city as well, more
// details"): parked bikes, benches, bins, flower tubs, granite bollards, electric boxes, signboards, cafe tables, yellow
// letter boxes, street lamps, flagpoles, manhole covers. Built from the house's own pieces and pictures, so they cost no
// extra materials except one (street.png, drawn by scripts/unity/street_textures.py). No real company is named.
//
// Everything is drawn in its own frame: x along the street, z towards the road, y up. Where things stand is
// TownDressing.Street.cs. Detail = false draws only what can be seen from far away: lamps and flagpoles.
using UnityEngine;

namespace DriveSim.Game
{
    public enum Thing { Lamp, OldLamp, Bikes, Bench, Bin, Tub, Bollards, ElectricBox, Board, Cafe, LetterBox, Flagpole, GardenPost, WheelBin, Manhole, Gully, Seal, Patch }

    public sealed partial class SwedishHouse
    {
        // ---- LOOK: the Visual lane may change anything between here and END LOOK. Rules: docs/agents/figures.md
        static readonly Color Iron = C(46, 50, 52), LampSteel = C(92, 98, 102), Slat = C(168, 122, 78), Tub = C(182, 178, 170), BoxGreen = C(112, 126, 112), LetterYellow = C(238, 190, 34), LampGlass = C(250, 246, 226);
        static readonly Color[] BikePaint = { C(40, 44, 50), C(40, 44, 50), C(150, 40, 38), C(44, 84, 120), C(60, 104, 84), C(224, 216, 196), C(120, 150, 160) };
        static readonly Color[] Parasols = { C(214, 204, 178), C(150, 44, 40), C(46, 78, 66), C(226, 178, 76) };
        static readonly Color FlagBlue = C(0, 92, 160), FlagYellow = C(250, 200, 30);
        // ---- END LOOK

        /// <summary>One thing standing at `at` with its front towards toRoad. The same arguments always give the same one.</summary>
        public static void Street(HouseMesh mesh, bool detail, Thing thing, Vector3 at, Vector3 toRoad, int seed)
        {
            if (!detail && thing != Thing.Lamp && thing != Thing.OldLamp && thing != Thing.Flagpole) return;
            var g = new SwedishHouse(mesh, detail, at, toRoad, seed);
            switch (thing)
            {
                case Thing.Lamp: g.StreetLamp(); break;
                case Thing.OldLamp: g.TownLamp(); break;
                case Thing.Bikes: g.BikeRow(); break;
                case Thing.Bench: g.ParkBench(); break;
                case Thing.Bin: g.LitterBin(); break;
                case Thing.Tub: g.FlowerTub(); break;
                case Thing.Bollards: for (int k = -1; k <= 1; k++) { g.Tube(Surf.Plaster, Granite, L(k * 1.5f, 0f, 0f), 0.13f, 0.11f, 0.72f, 8); g.Tube(Surf.Plaster, Granite, L(k * 1.5f, 0.72f, 0f), 0.11f, 0.02f, 0.07f, 8); } break;
                case Thing.ElectricBox: g.PowerBox(); break;
                case Thing.Board: g.SignBoard(); break;
                case Thing.Cafe: g.CafeTables(); break;
                case Thing.LetterBox: g.YellowBox(); break;
                case Thing.Flagpole: g.Flag(); break;
                case Thing.GardenPost: g.Tube(Surf.Panel, White, L(0f, 0f, 0f), 0.04f, 0.04f, 1.0f, 5); g.Box(Surf.Metal, g.Pick(Doors), 0f, 0.98f, 0f, 0.26f, 0.32f, 0.38f, true); g.Box(Surf.Metal, Iron, 0f, 1.30f, 0.01f, 0.30f, 0.03f, 0.43f, true); break;
                case Thing.WheelBin: g.Box(Surf.Metal, g.Chance(0.5f) ? C(58, 84, 62) : C(64, 66, 68), 0f, 0.08f, 0f, 0.52f, 0.86f, 0.56f, false); g.Box(Surf.Metal, C(44, 58, 48), 0f, 0.94f, -0.02f, 0.58f, 0.08f, 0.66f, true); break;
                case Thing.Manhole: g.Decal(0, 300, 256, 256, 0.34f, 0.34f); break;
                case Thing.Gully: g.Decal(256, 300, 256, 256, 0.26f, 0.26f); break;
                case Thing.Seal: g.Decal(g.Chance(0.5f) ? 0 : 512, 564, 512, 196, 1.9f, 0.74f); break;
                default: g.Decal(0, 768, 1024, 128, 3.6f, 0.45f); break;
            }
        }

        // ---- the things

        void StreetLamp()
        {
            const float h = 6.0f; int n = detail ? 7 : 3;
            Tube(Surf.Metal, LampSteel, L(0, 0, 0), 0.085f, 0.085f, 1.1f, n); Tube(Surf.Metal, LampSteel, L(0, 1.1f, 0), 0.06f, 0.04f, h - 1.1f, n);
            Beam(Surf.Metal, LampSteel, L(0, h - 0.10f, -0.03f), L(0, 0.16f, 1.15f), 0.055f);
            Box(Surf.Metal, LampSteel, 0f, h + 0.04f, 1.32f, 0.24f, 0.07f, 0.56f, true);
            if (!detail) return;
            Box(Surf.Plaster, LampGlass, 0f, h + 0.025f, 1.36f, 0.17f, 0.02f, 0.36f, true); Box(Surf.Metal, C(70, 76, 80), 0f, 0.55f, 0.084f, 0.09f, 0.32f, 0.012f, false);
        }

        /// <summary>The black cast-iron lamp of an old town centre: a fluted foot and a six-sided lantern.</summary>
        void TownLamp()
        {
            int n = detail ? 8 : 3; Tube(Surf.Metal, Iron, L(0, 0, 0), 0.15f, 0.11f, 0.5f, n); Tube(Surf.Metal, Iron, L(0, 0.5f, 0), 0.06f, 0.04f, 3.3f, n);
            Tube(Surf.Plaster, LampGlass, L(0, 3.9f, 0), 0.11f, 0.19f, 0.44f, detail ? 6 : 3); Tube(Surf.Metal, Iron, L(0, 4.34f, 0), 0.25f, 0.03f, 0.2f, detail ? 6 : 3);
            if (!detail) return;
            Tube(Surf.Metal, Iron, L(0, 0.5f, 0), 0.10f, 0.06f, 0.08f, n); Tube(Surf.Metal, Iron, L(0, 2.9f, 0), 0.065f, 0.065f, 0.07f, n); Tube(Surf.Metal, Iron, L(0, 3.8f, 0), 0.05f, 0.13f, 0.1f, 6); Tube(Surf.Metal, Iron, L(0, 4.54f, 0), 0.03f, 0.008f, 0.12f, 5);
            for (int k = 0; k < 6; k++) { float a = k * Mathf.PI / 3f; Vector3 d = L(Mathf.Cos(a), 0, Mathf.Sin(a)); Strut(Iron, d * 0.115f + L(0, 3.9f, 0), d * 0.195f + L(0, 4.35f, 0), 0.012f); }
        }

        /// <summary>A rack with some bikes in it, parked along the kerb at a slant.</summary>
        void BikeRow()
        {
            int n = 3 + rng.Next(3);
            for (int k = 0; k < n; k++)
            {
                float x = (k - (n - 1) * 0.5f) * 0.62f;
                if (k > 0 && Chance(0.18f)) continue;   // an empty place
                float turn = 1.05f + (Rand() - 0.5f) * 0.12f; if (Chance(0.5f)) turn += Mathf.PI;
                Bike(L(x, 0, 0), L(Mathf.Cos(turn), 0, Mathf.Sin(turn)), (Rand() - 0.5f) * 0.16f, Pick(BikePaint), Chance(0.5f));
            }
        }

        /// <summary>One picture seen from the side, with a real saddle, handlebar, rack and tyres so it has a width.</summary>
        void Bike(Vector3 at, Vector3 fwd, float lean, Color paint, bool lady)
        {
            const float s = 0.94f; Vector3 side = Vector3.Cross(Vector3.up, fwd), up = (Vector3.up + side * lean).normalized;
            System.Func<float, float, float, Vector3> q = (x, y, z) => at + fwd * ((x - 0.9f) * s) + up * (y * s) + side * z;
            Cut(q(0, 0, 0), fwd * 1.8f * s, up * 1.05f * s, side, lady ? 512 : 0, 0, 512, 300, paint);
            Strut(C(44, 44, 46), q(1.06f, 0.965f, -0.28f), q(1.06f, 0.965f, 0.28f), 0.03f); Strut(C(176, 178, 182), q(1.20f, 0.95f, -0.10f), q(1.06f, 0.965f, -0.26f), 0.02f); Strut(C(176, 178, 182), q(1.20f, 0.95f, 0.10f), q(1.06f, 0.965f, 0.26f), 0.02f);
            Vector3 f = fwd * s, w = side; Color dark = C(40, 40, 42);
            QuadOut(Surf.Plaster, dark, q(0.52f, 0.915f, -0.08f), f * 0.28f, w * 0.16f, Vector3.up);
            QuadOut(Surf.Plaster, dark, q(0.10f, 0.735f, -0.06f), f * 0.45f, w * 0.12f, Vector3.up);
            foreach (float x in new[] { 0.35f, 1.45f }) QuadOut(Surf.Plaster, dark, q(x - 0.21f, 0.655f, -0.022f), f * 0.42f, w * 0.044f, Vector3.up);
            if (lady) { Color wick = C(142, 106, 66); QuadOut(Surf.Panel, wick, q(1.31f, 0.70f, -0.14f), up * 0.21f, w * 0.28f, -fwd); QuadOut(Surf.Panel, wick, q(1.60f, 0.70f, -0.14f), up * 0.21f, w * 0.28f, fwd); QuadOut(Surf.Panel, C(96, 70, 44), q(1.31f, 0.80f, -0.14f), f * 0.29f, w * 0.28f, Vector3.up); foreach (int z in new[] { -1, 1 }) QuadOut(Surf.Panel, wick, q(1.31f, 0.70f, z * 0.14f), f * 0.29f, up * 0.21f, side * z); }
        }

        void ParkBench()
        {
            Color wood = Chance(0.3f) ? C(64, 92, 74) : Slat;   // looks away from the road, towards the houses
            foreach (float x in new[] { -0.75f, 0.75f }) { Box(Surf.Metal, Iron, x, 0f, -0.18f, 0.05f, 0.43f, 0.05f, false); Box(Surf.Metal, Iron, x, 0f, 0.18f, 0.05f, 0.43f, 0.05f, false); Box(Surf.Metal, Iron, x, 0.40f, 0f, 0.05f, 0.04f, 0.44f, true); Strut(Iron, L(x, 0.42f, 0.19f), L(x, 0.88f, 0.30f), 0.045f); }
            for (int k = 0; k < 4; k++) Box(Surf.Panel, wood, 0f, 0.44f, -0.19f + k * 0.115f, 1.8f, 0.035f, 0.095f, true);
            for (int k = 0; k < 3; k++) Box(Surf.Panel, wood, 0f, 0.54f + k * 0.125f, 0.215f + k * 0.03f, 1.8f, 0.095f, 0.03f, true);
        }

        void LitterBin()
        {
            Color c = Chance(0.5f) ? C(48, 74, 58) : C(62, 66, 70); Tube(Surf.Metal, c, L(0, 0.06f, 0), 0.23f, 0.25f, 0.72f, 10); Tube(Surf.Metal, Iron, L(0, 0f, 0), 0.19f, 0.19f, 0.07f, 8);
            Tube(Surf.Metal, C(24, 26, 28), L(0, 0.78f, 0), 0.20f, 0.20f, 0.13f, 8); Tube(Surf.Metal, c, L(0, 0.91f, 0), 0.27f, 0.06f, 0.10f, 10);
        }

        void FlowerTub()
        {
            bool round = Chance(0.5f); float r = 0.42f;
            if (round) { Tube(Surf.Stone, Tub, L(0, 0, 0), 0.31f, r, 0.5f, 12); Disc(Surf.Plaster, C(66, 50, 38), L(0, 0.46f, 0), r - 0.02f, 12); }
            else { Box(Surf.Panel, C(120, 92, 64), 0f, 0f, 0f, 1.3f, 0.46f, 0.6f, false); Box(Surf.Panel, C(66, 50, 38), 0f, 0.46f, 0f, 1.2f, 0.01f, 0.5f, false); }
            int n = round ? 1 : 3;
            for (int k = 0; k < n; k++) SwedishTree.Draw(mesh, detail, Chance(0.5f) ? Green.Rose : Green.Spirea, origin + Turn(L((k - (n - 1) * 0.5f) * 0.4f, 0.40f, 0f)), 0.48f + Rand() * 0.12f, rng.Next());
        }

        void PowerBox()
        {
            Box(Surf.Stone, Granite, 0f, 0f, 0f, 1.06f, 0.1f, 0.40f, false); Box(Surf.Metal, BoxGreen, 0f, 0.1f, 0f, 1.0f, 0.92f, 0.34f, false); Box(Surf.Metal, C(96, 108, 96), 0f, 1.02f, 0f, 1.06f, 0.05f, 0.40f, true);
            foreach (int s in new[] { -1, 1 }) { QuadOut(Surf.Plaster, C(60, 68, 60), L(-0.006f, 0.14f, s * 0.172f), L(0.012f, 0, 0), L(0, 0.84f, 0), L(0, 0, s)); QuadOut(Surf.Plaster, LetterYellow, L(0.2f, 0.72f, s * 0.173f), L(0.13f, 0, 0), L(0, 0.12f, 0), L(0, 0, s)); }
        }

        /// <summary>The folding board a cafe or kiosk puts out; read by people walking and driving past.</summary>
        void SignBoard()
        {
            int k = rng.Next(3), x = k == 0 ? 512 : k == 1 ? 692 : 872, w = k == 2 ? 152 : 180;
            foreach (int s in new[] { -1, 1 })   // two leaves, one facing each way along the street
            {
                Vector3 n = L(s, 0, 0), r = Vector3.Cross(n, Vector3.up) * 0.62f, u = L(-s * 0.20f, 0.92f, 0);
                Cut(L(s * 0.24f, 0.02f, 0) - r * 0.5f, r, u, (n + Vector3.up * 0.2f).normalized, x, 300, w, 256, Color.white);
            }
        }

        void CafeTables()
        {
            bool shade = Chance(0.6f); Color cloth = Pick(Parasols), seat = Chance(0.5f) ? Slat : C(196, 196, 190);
            foreach (float x in new[] { -0.95f, 0.95f })
            {
                Tube(Surf.Metal, Iron, L(x, 0, 0), 0.16f, 0.03f, 0.05f, 8); Tube(Surf.Metal, Iron, L(x, 0.05f, 0), 0.025f, 0.025f, 0.67f, 5); Tube(Surf.Panel, seat, L(x, 0.72f, 0), 0.31f, 0.31f, 0.03f, 12); Disc(Surf.Panel, seat, L(x, 0.751f, 0), 0.31f, 12);
                foreach (int s in new[] { -1, 1 })
                {
                    float cx = x + s * 0.55f; Box(Surf.Panel, seat, cx, 0.44f, 0f, 0.36f, 0.03f, 0.36f, true); Box(Surf.Panel, seat, cx + s * 0.18f, 0.62f, 0f, 0.025f, 0.22f, 0.34f, true);
                    foreach (int z in new[] { -1, 1 }) { Strut(Iron, L(cx - s * 0.16f, 0, z * 0.16f), L(cx - s * 0.16f, 0.44f, z * 0.16f), 0.02f); Strut(Iron, L(cx + s * 0.20f, 0, z * 0.16f), L(cx + s * 0.18f, 0.84f, z * 0.16f), 0.02f); }
                }
            }
            if (!shade) return;
            Tube(Surf.Panel, Slat, L(0, 0, 0), 0.025f, 0.02f, 2.45f, 6); Tube(Surf.Stone, Granite, L(0, 0, 0), 0.24f, 0.22f, 0.09f, 10);
            // Eight cloth panels, seen from above and from below.
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI / 4f, b = a + Mathf.PI / 4f; Vector3 top = L(0, 2.45f, 0), p = L(Mathf.Cos(a) * 0.78f, 2.08f, Mathf.Sin(a) * 0.78f), q = L(Mathf.Cos(b) * 0.78f, 2.08f, Mathf.Sin(b) * 0.78f); Vector3 o = (p + q).normalized;
                Tri(Surf.Plaster, cloth, top, p, q, o); Tri(Surf.Plaster, cloth * 0.62f, top, p, q, -Vector3.up); QuadOut(Surf.Plaster, cloth, p - L(0, 0.13f, 0), q - p, L(0, 0.13f, 0), L(o.x, 0, o.z));
            }
        }

        void YellowBox()
        {
            Tube(Surf.Metal, Iron, L(0, 0, 0), 0.035f, 0.035f, 1.0f, 6); Box(Surf.Metal, LetterYellow, 0f, 0.92f, 0f, 0.44f, 0.56f, 0.34f, true); Box(Surf.Metal, LetterYellow, 0f, 1.48f, 0f, 0.48f, 0.04f, 0.38f, true);
            foreach (int s in new[] { -1, 1 }) { QuadOut(Surf.Plaster, C(40, 40, 42), L(-0.15f, 1.36f, s * 0.172f), L(0.30f, 0, 0), L(0, 0.035f, 0), L(0, 0, s)); QuadOut(Surf.Plaster, FlagBlue, L(-0.08f, 1.10f, s * 0.172f), L(0.16f, 0, 0), L(0, 0.14f, 0), L(0, 0, s)); }
        }

        /// <summary>A white pole with the Swedish flag, blowing a little: 5:2:9 by 4:2:4, as the law has it.</summary>
        void Flag()
        {
            const float h = 8.2f, W = 2.0f, H = 1.25f; Tube(Surf.Plaster, White, L(0, 0, 0), 0.065f, 0.035f, h, detail ? 8 : 3); Tube(Surf.Plaster, LetterYellow, L(0, h, 0), 0.07f, 0.02f, 0.1f, detail ? 6 : 3);
            float a = Rand() * 6.28f, phase = Rand() * 6.28f; Vector3 along = L(Mathf.Cos(a), 0, Mathf.Sin(a)), side = Vector3.Cross(Vector3.up, along);
            System.Func<float, Vector3> hang = t => along * (W * t * 0.93f) + side * (0.13f * t * Mathf.Sin(t * 7f + phase)) - Vector3.up * (0.22f * t * t);
            float[] xs = { 0f, 5f / 16f, 7f / 16f, 11.5f / 16f, 1f }, ys = { 0f, 0.4f, 0.6f, 1f };
            for (int i = 0; i < 4; i++) for (int j = 0; j < 3; j++)
            {
                Vector3 p = hang(xs[i]) + L(0, h - 0.12f - H + ys[j] * H, 0), r = hang(xs[i + 1]) - hang(xs[i]), u = L(0, (ys[j + 1] - ys[j]) * H, 0); Color c = i == 1 || j == 1 ? FlagYellow : FlagBlue;
                Cut(p, r, u, (side + Vector3.up * 0.3f).normalized, 8, 904, 112, 112, c);
            }
        }

        // ---- shapes

        /// <summary>A round post from o, r0 wide at the foot and r1 at the top, h high. No lids.</summary>
        void Tube(Surf s, Color c, Vector3 o, float r0, float r1, float h, int sides)
        {
            var p = mesh.Of(s); int first = p.V.Count; float t = TileM[(int)s]; Color32 k = c; k.a = 255; float slope = (r0 - r1) / h;
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides; Vector3 d = L(Mathf.Cos(a), 0, Mathf.Sin(a)), n = Turn((d + Vector3.up * slope).normalized), tan = Turn(L(-d.z, 0, d.x)); float u = i * 2f * Mathf.PI * Mathf.Max(r0, r1) / sides / t;
                p.V.Add(origin + Turn(o + d * r0)); p.V.Add(origin + Turn(o + d * r1 + Vector3.up * h)); p.UV.Add(new Vector2(u, o.y / t)); p.UV.Add(new Vector2(u, (o.y + h) / t));
                for (int e = 0; e < 2; e++) { p.N.Add(n); p.T.Add(new Vector4(tan.x, tan.y, tan.z, -1f)); p.C.Add(k); }
            }
            for (int i = 0; i < sides; i++) { int v = first + i * 2; bool flip = Vector3.Dot(Vector3.Cross(p.V[v + 1] - p.V[v], p.V[v + 3] - p.V[v]), p.N[v]) < 0f; p.I.Add(v); p.I.Add(flip ? v + 3 : v + 1); p.I.Add(flip ? v + 1 : v + 3); p.I.Add(v); p.I.Add(flip ? v + 2 : v + 3); p.I.Add(flip ? v + 3 : v + 2); }
        }

        void Disc(Surf s, Color c, Vector3 o, float r, int sides)
        { for (int k = 0; k < sides; k++) { float a = k * Mathf.PI * 2f / sides, b = (k + 1) * Mathf.PI * 2f / sides; Tri(s, c, o, o + L(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r), o + L(Mathf.Cos(b) * r, 0, Mathf.Sin(b) * r), Vector3.up); } }

        /// <summary>A thin three-sided rod from a to b.</summary>
        void Strut(Color c, Vector3 a, Vector3 b, float t)
        {
            Vector3 d = (b - a).normalized, x = Vector3.Cross(d, Mathf.Abs(d.y) > 0.9f ? Vector3.right : Vector3.up).normalized, y = Vector3.Cross(x, d);
            for (int k = 0; k < 3; k++) { float p = k * 2.0944f, q = p + 2.0944f; Vector3 u = (x * Mathf.Cos(p) + y * Mathf.Sin(p)) * t * 0.58f, v = (x * Mathf.Cos(q) + y * Mathf.Sin(q)) * t * 0.58f; QuadOut(Surf.Metal, c, a + u, b - a, v - u, u + v); }
        }

        /// <summary>A piece of street.png (pixels, from the top left) on the parallelogram o, r, u; seen from both sides.</summary>
        void Cut(Vector3 o, Vector3 r, Vector3 u, Vector3 n, int px, int py, int pw, int ph, Color c)
        {
            var p = mesh.Of(Surf.Street); int i = p.V.Count; const float S = 1024f; float u0 = (px + 1) / S, u1 = (px + pw - 1) / S, v0 = 1f - (py + ph - 1) / S, v1 = 1f - (py + 1) / S; Vector3 wn = Turn(n); Color32 k = c; k.a = 255;
            p.V.Add(origin + Turn(o)); p.V.Add(origin + Turn(o + u)); p.V.Add(origin + Turn(o + u + r)); p.V.Add(origin + Turn(o + r));
            p.UV.Add(new Vector2(u0, v0)); p.UV.Add(new Vector2(u0, v1)); p.UV.Add(new Vector2(u1, v1)); p.UV.Add(new Vector2(u1, v0));
            for (int e = 0; e < 4; e++) { p.N.Add(wn); p.T.Add(new Vector4(1f, 0f, 0f, 1f)); p.C.Add(k); }
            bool flip = Vector3.Dot(Vector3.Cross(u, r), n) < 0f; p.I.Add(i); p.I.Add(flip ? i + 2 : i + 1); p.I.Add(flip ? i + 1 : i + 2); p.I.Add(i); p.I.Add(flip ? i + 3 : i + 2); p.I.Add(flip ? i + 2 : i + 3);
        }

        /// <summary>A picture lying on the road, half sizes hx along the street and hz across it.</summary>
        void Decal(int px, int py, int pw, int ph, float hx, float hz) { Cut(L(-hx, 0, -hz), L(hx * 2f, 0, 0), L(0, 0, hz * 2f), Vector3.up, px, py, pw, ph, Color.white); }
    }
}
