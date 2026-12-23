// Swedish trees and garden plants, built in code (Kirill, 2026-12-23: "make the trees look more realistic").
//
// A tree is a bent trunk with branches and a crown of flat cards, each a picture of a twig with its leaves cut out
// (leaf.png, drawn by scripts/unity/tree_textures.py). The cards take their light from the crown as a whole, not from
// the way each one happens to lie, which is what makes a heap of cards read as one round, shaded crown.
// Detail = true: 60-150 cards, 200-600 triangles. Detail = false: about 20 larger cards, for further away.
using UnityEngine;

namespace DriveSim.Game
{
    public enum Green { Birch, Linden, Pine, Spruce, Lilac, Spirea, Rose, Grass }

    public static class SwedishTree
    {
        // ---- LOOK: the Visual lane may change anything between here and END LOOK. Rules: docs/agents/figures.md
        // Multiplied with the pictures, so near white. One tree gets one colour between the two.
        static readonly Color[] TintA = { new Color(1.00f, 1.00f, 0.92f), new Color(0.88f, 0.95f, 0.86f), new Color(0.92f, 0.96f, 0.94f), new Color(0.86f, 0.92f, 0.86f), new Color(0.92f, 0.96f, 0.92f), Color.white, Color.white, Color.white };
        static readonly Color[] TintB = { new Color(0.90f, 0.98f, 0.82f), new Color(1.00f, 1.00f, 0.90f), new Color(1.00f, 1.00f, 0.92f), new Color(1.00f, 1.00f, 0.96f), Color.white, new Color(0.92f, 0.96f, 0.90f), new Color(0.94f, 0.94f, 0.94f), new Color(0.90f, 0.94f, 0.84f) };
        static readonly Color PineTop = new Color(1.0f, 0.86f, 0.66f), SpruceBark = new Color(0.78f, 0.76f, 0.76f);
        // ---- END LOOK

        /// <summary>Cards in the detailed crowns compared with a computer. Less on a phone, where see-through pixels are
        /// what costs; the cards grow to cover the same crown.</summary>
        static float Fullness { get { return Application.isMobilePlatform ? 0.6f : 1f; } }

        sealed class Pen
        {
            public HouseMesh M; public bool Detail; public System.Random Rng; public Vector3 Foot, Middle; public Color Tint;
            public float R() { return (float)Rng.NextDouble(); }
            public float R(float a, float b) { return a + (b - a) * (float)Rng.NextDouble(); }
        }

        /// <summary>One tree or plant standing at foot, h high. The same arguments always give the same one.</summary>
        public static void Draw(HouseMesh mesh, bool detail, Green kind, Vector3 foot, float h, int seed)
        {
            var p = new Pen { M = mesh, Detail = detail, Rng = new System.Random(seed), Foot = foot };
            p.Tint = Color.Lerp(TintA[(int)kind], TintB[(int)kind], p.R());
            switch (kind)
            {
                case Green.Birch: Birch(p, h); break;
                case Green.Linden: Linden(p, h); break;
                case Green.Pine: Pine(p, h); break;
                case Green.Spruce: Spruce(p, h); break;
                case Green.Grass: if (detail) Tuft(p, h); break;
                default: Shrub(p, h, kind == Green.Lilac ? 4 : kind == Green.Spirea ? 5 : 6); break;
            }
        }

        static int Count(Pen p, int near, int far) { return p.Detail ? Mathf.RoundToInt(near * Fullness) : far; }
        static float Grow(Pen p, float far) { return p.Detail ? 1f / Mathf.Sqrt(Fullness) : far; }

        // ---- the kinds

        /// <summary>A white, slightly leaning stem that runs all the way up; fine branches go up and out, and the twigs hang.</summary>
        static void Birch(Pen p, float h)
        {
            Vector3 lean = new Vector3(p.R(-1f, 1f), 0f, p.R(-1f, 1f)) * h * 0.035f, bow = new Vector3(p.R(-1f, 1f), 0f, p.R(-1f, 1f)) * h * 0.03f;
            System.Func<float, Vector3> stem = t => p.Foot + Vector3.up * (h * 0.94f * t) + lean * t + bow * Mathf.Sin(t * Mathf.PI);
            Stem(p, stem, h * 0.0165f, h * 0.003f, p.Detail ? 7 : 3, p.Detail ? 7 : 4, 0f, Color.white, new Color(0.86f, 0.84f, 0.82f));
            float r = h * p.R(0.19f, 0.235f); p.Middle = stem(0.6f);
            if (p.Detail) for (int k = 0; k < 9; k++)
            {
                float t = 0.26f + 0.6f * k / 9f, a = k * 2.4f + p.R(-0.4f, 0.4f); Vector3 o = stem(t), d = Out(a);
                float len = r * (0.95f - 0.5f * t);
                Limb(p, o, o + d * len * 0.6f + Vector3.up * len * 0.75f, o + d * len + Vector3.up * len * 0.95f, h * 0.0045f, 0f, new Color(0.72f, 0.68f, 0.66f));
            }
            int n = Count(p, 135, 24); float size = h * 0.066f * Grow(p, 2.1f);
            for (int k = 0; k < n; k++)
            {
                float t = (k + p.R()) / n, y = 0.27f + 0.71f * t, u = Mathf.Sqrt(p.R()), a = k * 2.39996f + p.R(-0.5f, 0.5f);
                // Widest a third of the way up the crown, narrow at the top; boughs stand out, with sky between them.
                float wide = r * Mathf.Pow(Mathf.Clamp01(t * 2.6f + 0.22f), 0.7f) * Mathf.Pow(1f - t, 0.6f) * (1f + 0.10f * Mathf.Sin(3f * a + 11f * t)) + h * 0.012f;
                Vector3 at = stem(Mathf.Min(1f, y / 0.94f)) + Out(a) * wide * u; float light = Light(u, t);
                if (p.R() < 0.55f)   // twigs that hang
                {
                    Vector3 side = Out(a + Mathf.PI * 0.5f + p.R(-1.1f, 1.1f)), up = (Vector3.up - Out(a) * p.R(0f, 0.35f)).normalized;
                    Card(p, at - Vector3.up * size * 0.4f, side * size * p.R(0.75f, 1.1f), up * size * p.R(0.95f, 1.35f), 0, light, new Vector3(1f, 0.6f, 1f));
                }
                else Facing(p, at, (Out(a) * u + Vector3.up * p.R(-0.2f, 0.9f) + Out(p.R(0f, 6.28f)) * 0.7f).normalized, size * p.R(0.8f, 1.15f), 8, light, new Vector3(1f, 0.6f, 1f));
            }
        }

        /// <summary>A short stem that parts into limbs, and a round, dense crown.</summary>
        static void Linden(Pen p, float h)
        {
            Vector3 bow = new Vector3(p.R(-1f, 1f), 0f, p.R(-1f, 1f)) * h * 0.02f; float fork = 0.36f;
            System.Func<float, Vector3> stem = t => p.Foot + Vector3.up * (h * 0.62f * t) + bow * Mathf.Sin(t * Mathf.PI);
            Stem(p, stem, h * 0.023f, h * 0.010f, p.Detail ? 8 : 4, p.Detail ? 5 : 3, 0.5f, new Color(0.92f, 0.92f, 0.92f), Color.white);
            Vector3 r = new Vector3(h * p.R(0.27f, 0.33f), h * 0.36f, 0f); r.z = r.x * p.R(0.9f, 1.1f); Vector3 mid = p.Foot + Vector3.up * h * 0.63f; p.Middle = mid - Vector3.up * h * 0.08f;
            if (p.Detail) for (int k = 0; k < 7; k++)
            {
                float a = k * 2.4f, up = p.R(0.35f, 0.75f); Vector3 o = stem(fork + 0.09f * k), d = Out(a);
                Limb(p, o, o + d * r.x * 0.3f + Vector3.up * h * 0.12f, o + d * r.x * 0.6f + Vector3.up * h * (0.2f + 0.16f * up), h * 0.0085f, 0.5f, Color.white);
            }
            // The outline of a real crown is boughs, not a ball: lumps around it.
            float w1 = p.R(0f, 6f), w2 = p.R(0f, 6f);
            int n = Count(p, 150, 26); float size = h * 0.092f * Grow(p, 1.95f);
            for (int k = 0; k < n; k++)
            {
                float v = 1f - 2f * (k + 0.5f) / n, a = k * 2.39996f, c = Mathf.Sqrt(1f - v * v), u = Mathf.Pow(p.R(), 0.33f);
                float lump = 1f + 0.13f * Mathf.Sin(3f * a + w1 + 2.5f * v) + 0.09f * Mathf.Sin(5f * a + w2 - 4f * v);
                Vector3 d = new Vector3(Mathf.Cos(a) * c, v, Mathf.Sin(a) * c), at = mid + new Vector3(d.x * r.x, d.y * r.y * (v < 0f ? 0.78f : 1f), d.z * r.z) * (u * lump * 0.92f);
                Facing(p, at, (d + new Vector3(p.R(-0.8f, 0.8f), p.R(-0.5f, 0.8f), p.R(-0.8f, 0.8f))).normalized, size * p.R(0.85f, 1.25f), p.R() < 0.6f ? 1 : 8, Light(u, v * 0.5f + 0.5f), Vector3.one);
            }
        }

        /// <summary>A long bare stem, rust-coloured high up, with the needles in flat clouds at the top.</summary>
        static void Pine(Pen p, float h)
        {
            Vector3 bow = new Vector3(p.R(-1f, 1f), 0f, p.R(-1f, 1f)) * h * 0.03f;
            System.Func<float, Vector3> stem = t => p.Foot + Vector3.up * (h * 0.93f * t) + bow * Mathf.Sin(t * 4.2f);
            Stem(p, stem, h * 0.0185f, h * 0.006f, p.Detail ? 7 : 3, p.Detail ? 7 : 4, 0.5f, new Color(0.86f, 0.84f, 0.84f), PineTop);
            p.Middle = p.Foot + Vector3.up * h * 0.72f;
            int clouds = p.Detail ? 10 : 7, each = p.Detail ? Mathf.RoundToInt(11 * Fullness) : 3; float size = h * 0.072f * Grow(p, 1.7f);
            for (int c = 0; c < clouds; c++)
            {
                float t = c / (clouds - 1f), a = c * 2.4f + p.R(-0.5f, 0.5f), reach = h * (0.21f - 0.17f * t) * p.R(0.8f, 1.15f), r = h * (0.095f - 0.025f * t);
                Vector3 o = stem(0.55f + 0.43f * t), at = o + Out(a) * reach + Vector3.up * h * 0.035f;
                if (p.Detail) Limb(p, o, o + Out(a) * reach * 0.55f - Vector3.up * h * 0.004f, at, h * 0.0055f, 0.5f, PineTop);
                for (int k = 0; k < each; k++)
                {
                    float b = k * 2.39996f, u = Mathf.Sqrt((k + 0.5f) / each); Vector3 q = at + Out(b) * r * u * 1.25f + Vector3.up * r * p.R(-0.25f, 0.55f) * (1.15f - u);
                    Facing(p, q, (Out(b) * u + Vector3.up * p.R(0.2f, 1.2f) + Out(p.R(0f, 6.28f)) * 0.6f).normalized, size * p.R(0.85f, 1.2f), 2, Mathf.Lerp(0.7f, 1f, 0.5f * u + 0.5f * t), new Vector3(1f, 1.5f, 1f));
                }
            }
        }

        /// <summary>A straight stem and whorl upon whorl of drooping branches, down to the grass.</summary>
        static void Spruce(Pen p, float h)
        {
            Stem(p, t => p.Foot + Vector3.up * (h * 0.97f * t), h * 0.016f, h * 0.002f, p.Detail ? 6 : 3, 2, 0.5f, SpruceBark, SpruceBark);
            p.Middle = p.Foot + Vector3.up * h * 0.3f;
            int whorls = p.Detail ? Mathf.RoundToInt(23 * Mathf.Sqrt(Fullness)) : 11, arms = p.Detail ? 6 : 4; float r = h * p.R(0.17f, 0.205f), turn = p.R(0f, 6f);
            for (int w = 0; w < whorls; w++)
            {
                float t = w / (float)whorls, y = 0.07f + 0.86f * t, len = r * Mathf.Pow(1f - t, 0.85f) + h * 0.022f;
                int m = t > 0.75f ? arms - 1 : arms;
                for (int k = 0; k < m; k++)
                {
                    float a = turn + w * 1.1f + (k + p.R(-0.22f, 0.22f)) * Mathf.PI * 2f / m, l = len * p.R(0.82f, 1.14f); Vector3 d = (Out(a) + Vector3.down * Mathf.Lerp(0.42f, -0.15f, t)).normalized;
                    Vector3 across = Out(a + Mathf.PI * 0.5f), up = Vector3.Cross(across, d); if (up.y < 0f) up = -up;
                    Vector3 o = p.Foot + Vector3.up * h * (y + p.R(-0.018f, 0.018f)); float light = Mathf.Lerp(0.8f, 1f, t);
                    // Two blades in a shallow roof, so a branch is seen from the side too.
                    for (int s = -1; s <= 1; s += 2)
                    {
                        if (!p.Detail && s > 0) break;
                        Vector3 v = (across + up * s * (p.Detail ? 0.8f : k % 2 == 0 ? 0.9f : -0.9f)).normalized;
                        Card(p, o + d * l * 0.5f, d * l * 0.5f, v * l * (p.Detail ? 0.42f : 0.62f), 3, light, new Vector3(1f, 0.35f, 1f));
                    }
                }
            }
            Card(p, p.Foot + Vector3.up * h * 0.93f, Vector3.up * h * 0.07f, Out(turn) * h * 0.022f, 3, 1f, Vector3.one); Card(p, p.Foot + Vector3.up * h * 0.93f, Vector3.up * h * 0.07f, Out(turn + 1.57f) * h * 0.022f, 3, 1f, Vector3.one);
        }

        static void Shrub(Pen p, float h, int cell)
        {
            float r = h * (cell == 4 ? 0.48f : 0.62f); p.Middle = p.Foot - Vector3.up * h * 0.35f;
            int n = Count(p, cell == 4 ? 34 : 22, 5); float size = h * 0.27f * Grow(p, 1.7f);
            for (int k = 0; k < n; k++)
            {
                float v = (k + 0.5f) / n, a = k * 2.39996f, c = Mathf.Sqrt(1f - v * v * 0.9f), u = p.R(0.55f, 0.9f);
                Vector3 d = new Vector3(Mathf.Cos(a) * c, v, Mathf.Sin(a) * c);
                bool flower = p.R() < 0.6f;
                Facing(p, p.Foot + new Vector3(d.x * r, 0.12f * h + d.y * h * 0.85f, d.z * r) * u, (d + Out(p.R(0f, 6.28f)) * 0.5f).normalized, size * p.R(0.85f, 1.2f), flower ? cell : 1, Mathf.Lerp(0.5f, 1f, v), Vector3.one);
            }
        }

        static void Tuft(Pen p, float h)
        {
            p.Middle = p.Foot - Vector3.up * h * 2f;   // grass takes its light from the sky, like the lawn it stands in
            for (int k = 0; k < 4; k++) { float a = k * 0.8f + p.R(0f, 0.5f); Card(p, p.Foot + Out(a + 1.57f) * p.R(-0.2f, 0.2f) + Vector3.up * h * 0.47f, Out(a) * h * 0.62f, Vector3.up * h * 0.5f, 7, 0.95f, Vector3.one); }
        }

        // ---- shapes

        static Vector3 Out(float a) { return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); }
        /// <summary>Daylight: u 0 at the stem to 1 at the edge of the crown, t 0 at its foot to 1 at its top.</summary>
        static float Light(float u, float t) { return Mathf.Lerp(0.6f, 1f, u) * Mathf.Lerp(0.84f, 1f, t); }

        static void Facing(Pen p, Vector3 at, Vector3 n, float half, int cell, float light, Vector3 round)
        {
            Vector3 x = Vector3.Cross(Mathf.Abs(n.y) > 0.9f ? Vector3.right : Vector3.up, n).normalized, y = Vector3.Cross(n, x);
            // Flowers stand up; leaves lie any way round.
            float a = cell == 4 ? p.R(-0.4f, 0.4f) : p.R(0f, 6.28f), c = Mathf.Cos(a), s = Mathf.Sin(a);
            Card(p, at, (x * c + y * s) * half, (y * c - x * s) * half, cell, light, round);
        }

        /// <summary>A card with half sides x and y showing one of the nine pictures. Its light comes from where it sits on
        /// the crown (round: how much each direction counts).</summary>
        static void Card(Pen p, Vector3 at, Vector3 x, Vector3 y, int cell, float light, Vector3 round)
        {
            var q = p.M.Of(Surf.Leaf); int i = q.V.Count; const float C = 1f / 3f, In = 0.004f;
            float u0 = cell % 3 * C + In, v0 = cell / 3 * C + In, k = C - 2f * In; float shade = p.R(0.88f, 1.06f);
            Color c = p.Tint * shade; c.a = light;
            for (int e = 0; e < 4; e++)
            {
                float sx = e == 1 || e == 2 ? 1f : -1f, sy = e >= 2 ? 1f : -1f; Vector3 v = at + x * sx + y * sy;
                q.V.Add(v); q.N.Add((Vector3.Scale(Vector3.Lerp(at, v, 0.6f) - p.Middle, round).normalized + Vector3.up * 0.45f).normalized); q.T.Add(new Vector4(1f, 0f, 0f, 1f));
                q.UV.Add(new Vector2(u0 + (sx * 0.5f + 0.5f) * k, v0 + (sy * 0.5f + 0.5f) * k)); q.C.Add(c);
            }
            bool turn = Vector3.Dot(Vector3.Cross(y, x), at - p.Middle) < 0f;   // the front looks outward (both sides are drawn)
            q.I.Add(i); q.I.Add(turn ? i + 1 : i + 2); q.I.Add(turn ? i + 2 : i + 1); q.I.Add(i); q.I.Add(turn ? i + 2 : i + 3); q.I.Add(turn ? i + 3 : i + 2);
        }

        /// <summary>A tapering tube along a curve. u0: 0 birch bark, 0.5 brown bark.</summary>
        static void Stem(Pen p, System.Func<float, Vector3> at, float r0, float r1, int sides, int rings, float u0, Color low, Color high)
        {
            var q = p.M.Of(Surf.Bark); int first = q.V.Count; float len = 0f; Vector3 prev = at(0f);
            for (int k = 0; k <= rings; k++)
            {
                float t = k / (float)rings; Vector3 c = at(t); len += (c - prev).magnitude; prev = c;
                float r = Mathf.Lerp(r0, r1, t) * (k == 0 ? 1.35f : 1f);   // the root flare
                Color col = Color.Lerp(low, high, t); col.a = k == 0 ? 0.7f : 1f;
                for (int s = 0; s <= sides; s++)
                {
                    float a = s * Mathf.PI * 2f / sides; Vector3 n = Out(a);
                    q.V.Add(c + n * r - (k == 0 ? Vector3.up * 0.05f : Vector3.zero)); q.N.Add(n); q.T.Add(new Vector4(-n.z, 0f, n.x, 1f)); q.UV.Add(new Vector2(u0 + 0.02f + 0.46f * s / sides, len / 1.6f)); q.C.Add(col);
                }
            }
            for (int k = 0; k < rings; k++) for (int s = 0; s < sides; s++)
            {
                int i = first + k * (sides + 1) + s, j = i + sides + 1;
                q.I.Add(i); q.I.Add(j); q.I.Add(j + 1); q.I.Add(i); q.I.Add(j + 1); q.I.Add(i + 1);
            }
        }

        /// <summary>A branch from a through b to c: three sides, thin at the end.</summary>
        static void Limb(Pen p, Vector3 a, Vector3 b, Vector3 c, float r, float u0, Color col)
        {
            var q = p.M.Of(Surf.Bark); int first = q.V.Count; Vector3 dir = (c - a).normalized, x = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.right : Vector3.up).normalized, y = Vector3.Cross(x, dir);
            col.a = 0.75f;
            for (int k = 0; k < 3; k++) for (int s = 0; s <= 3; s++)
            {
                float ang = s * Mathf.PI * 2f / 3f; Vector3 n = x * Mathf.Cos(ang) + y * Mathf.Sin(ang), at = k == 0 ? a : k == 1 ? b : c;
                q.V.Add(at + n * r * (k == 0 ? 1f : k == 1 ? 0.7f : 0.2f)); q.N.Add(n); q.T.Add(new Vector4(dir.x, dir.y, dir.z, 1f)); q.UV.Add(new Vector2(u0 + 0.05f + 0.1f * s, k * 0.5f)); q.C.Add(col);
            }
            for (int k = 0; k < 2; k++) for (int s = 0; s < 3; s++)
            {
                int i = first + k * 4 + s, j = i + 4;
                // Outward winding whichever way the branch points.
                bool flip = Vector3.Dot(Vector3.Cross(q.V[j] - q.V[i], q.V[j + 1] - q.V[i]), q.N[i] + q.N[i + 1]) < 0f;
                q.I.Add(i); q.I.Add(flip ? j + 1 : j); q.I.Add(flip ? j : j + 1); q.I.Add(i); q.I.Add(flip ? i + 1 : j + 1); q.I.Add(flip ? j + 1 : i + 1);
            }
        }
    }
}
