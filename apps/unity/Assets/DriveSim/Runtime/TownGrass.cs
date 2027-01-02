// Real blades of grass round the learner (Kirill, 2027-01-02: "more realistic, stuff sticking out here and there"). The
// ground keeps its photograph; on top of it stand blades, tussocks, dry straws with seed heads, dandelions, daisies, cow
// parsley, broad leaves and small stones. Mown short in town and along the road, long in the fields.
//
// The ground is cut in squares. A square's blades are made once, when it comes near, in two layers: what sticks up and is
// seen from afar, and the dense short fill close by. Grass.shader lets them shrink into the ground at the edge, so nothing
// pops. Only as far as the quality allows: none at Simple, and none on a phone below Full.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriveSim.Game
{
    public sealed class TownGrass : MonoBehaviour
    {
        public const float Square = 8f;
        float fillM, tallM;   // how far the two layers reach; 0 = not drawn
        TownDressing town; int version = -1; float townTime; Material fillMat, tallMat;
        readonly Dictionary<Vector2Int, GameObject>[] squares = { new Dictionary<Vector2Int, GameObject>(), new Dictionary<Vector2Int, GameObject>() };
        readonly List<Vector2Int> gone = new List<Vector2Int>(); readonly GrassPatch patch = new GrassPatch();

        /// <summary>How much of it this quality can carry.</summary>
        public void Set(GraphicsLevel level)
        {
            bool phone = Application.isMobilePlatform, small = SystemInfo.graphicsMemorySize < 4000;   // all of it is up to 170 MB of blades
            fillM = level == GraphicsLevel.Full ? (phone ? 0f : small ? 14f : 24f) : 0f;
            tallM = level == GraphicsLevel.Full ? (phone ? 24f : small ? 34f : 58f) : level == GraphicsLevel.Medium && !phone ? 30f : 0f;
            DropAll(); Shader.SetGlobalVector("_DSGrass", Vector4.zero);
            if (tallM <= 0f) return;
            Shader s = LookMat.Find("Grass"); if (s == null) { tallM = fillM = 0f; return; }
            if (tallMat == null) { tallMat = new Material(s) { name = "Grass, tall", hideFlags = HideFlags.DontSave }; fillMat = new Material(s) { name = "Grass, fill", hideFlags = HideFlags.DontSave }; }
            tallMat.SetFloat("_Reach", tallM); fillMat.SetFloat("_Reach", fillM);
            Shader.SetGlobalVector("_DSGrass", new Vector4(1f, fillM, 0f, 0f));
        }

        /// <summary>Called each frame by LookDirector with the learner's camera.</summary>
        public void Follow(Vector3 eye)
        {
            if (tallM <= 0f) return;
            if (town == null) { if (Time.unscaledTime < townTime) return; townTime = Time.unscaledTime + 0.5f; var all = FindObjectsByType<TownDressing>(); if (all.Length == 0) return; town = all[0]; }
            if (town.BuiltFor == null) return;   // still being laid out
            bool first = town.GrassVersion != version; if (first) { DropAll(); version = town.GrassVersion; }
            Layer(0, tallM, eye, first ? 400 : 1); if (fillM > 0f) Layer(1, fillM, eye, first ? 400 : 1);
        }

        void Layer(int which, float reach, Vector3 eye, int most)
        {
            var have = squares[which]; gone.Clear();
            foreach (var kv in have) if (Away(kv.Key, eye) > reach + Square) gone.Add(kv.Key);
            foreach (var k in gone) { Drop(have[k]); have.Remove(k); }
            int cx = Mathf.FloorToInt(eye.x / Square), cz = Mathf.FloorToInt(eye.z / Square), n = Mathf.CeilToInt(reach / Square) + 1;
            for (; most > 0; most--)
            {
                float best = reach; Vector2Int at = default(Vector2Int);   // the nearest one still missing
                for (int x = cx - n; x <= cx + n; x++) for (int z = cz - n; z <= cz + n; z++) { var k = new Vector2Int(x, z); float d = Away(k, eye); if (d < best && !have.ContainsKey(k)) { best = d; at = k; } }
                if (best >= reach) return;
                have[at] = Make(at, which);
            }
        }

        static float Away(Vector2Int k, Vector3 eye)
        {
            float dx = Mathf.Max(0f, Mathf.Abs((k.x + 0.5f) * Square - eye.x) - Square * 0.5f), dz = Mathf.Max(0f, Mathf.Abs((k.y + 0.5f) * Square - eye.z) - Square * 0.5f);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>One square, or null where nothing grows (remembered, so it is not asked again).</summary>
        GameObject Make(Vector2Int k, int which)
        {
            patch.Grow(town, k.x, k.y, which == 1); if (patch.Pos.Count == 0) return null;
            var m = new Mesh { name = "grass", hideFlags = HideFlags.DontSave, indexFormat = patch.Pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(patch.Pos); m.SetNormals(patch.Nor); m.SetTangents(patch.Side); m.SetUVs(0, patch.Root); m.SetColors(patch.Col); m.SetTriangles(patch.Tri, 0);
            m.bounds = new Bounds(new Vector3(Square * 0.5f, 0.4f, Square * 0.5f), new Vector3(Square + 1f, 1.6f, Square + 1f)); m.UploadMeshData(true);
            var g = new GameObject("grass") { hideFlags = HideFlags.DontSave }; g.transform.SetParent(transform, false); g.transform.position = new Vector3(k.x * Square, 0f, k.y * Square);
            g.AddComponent<MeshFilter>().sharedMesh = m; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = which == 1 ? fillMat : tallMat;
            r.shadowCastingMode = ShadowCastingMode.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; r.lightProbeUsage = LightProbeUsage.Off;
            return g;
        }

        static void Kill(Object o) { if (o == null) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
        static void Drop(GameObject g) { if (g == null) return; Kill(g.GetComponent<MeshFilter>().sharedMesh); Kill(g); }
        void DropAll() { foreach (var s in squares) { foreach (var kv in s) Drop(kv.Value); s.Clear(); } version = -1; }
        void OnDestroy() { Shader.SetGlobalVector("_DSGrass", Vector4.zero); DropAll(); Kill(tallMat); Kill(fillMat); }
    }

    /// <summary>The blades of one square, as lists for a mesh. The same square is the same each time.</summary>
    public sealed class GrassPatch
    {
        public readonly List<Vector3> Pos = new List<Vector3>(30000), Nor = new List<Vector3>(30000);
        public readonly List<Vector4> Side = new List<Vector4>(30000);   // half the width, and w: what sways (1) and what does not (0)
        public readonly List<Vector4> Root = new List<Vector4>(30000);   // x, z and height of the foot; w: a number of its own + 2 for what has its own colour
        public readonly List<Color32> Col = new List<Color32>(30000);    // alpha: how far up, for the shade at the foot
        public readonly List<int> Tri = new List<int>(50000);
        uint s; float R() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return (s & 0xffffff) / 16777216f; }
        Vector3 foot; float own; bool raw;

        // ---- LOOK: the Visual lane may change anything between here and END LOOK. Colours multiply the meadow's own green.
        static readonly Color Fresh = new Color(1.12f, 1.14f, 0.92f), Deep = new Color(0.86f, 0.94f, 0.80f), Dry = new Color(1.75f, 1.38f, 1.55f);
        static readonly Color Straw = new Color(0.66f, 0.57f, 0.36f), Seed = new Color(0.56f, 0.44f, 0.27f), Stem = new Color(0.33f, 0.43f, 0.19f), Leaf = new Color(0.22f, 0.35f, 0.13f);
        static readonly Color Yellow = new Color(0.90f, 0.72f, 0.10f), White = new Color(0.88f, 0.89f, 0.84f), Clock = new Color(0.78f, 0.78f, 0.74f), Grit = new Color(0.47f, 0.46f, 0.44f);
        // ---- END LOOK

        static float Noise(float x, float z) { return Mathf.PerlinNoise(x + 731.3f, z + 417.7f); }

        public void Grow(TownDressing town, int cx, int cz, bool fill)
        {
            Pos.Clear(); Nor.Clear(); Side.Clear(); Root.Clear(); Col.Clear(); Tri.Clear();
            s = unchecked((uint)(cx * 73856093 ^ cz * 19349663 ^ (fill ? 83492791 : 1234577))) | 1u; for (int k = 0; k < 6; k++) R();
            int n = fill ? 22 : 11; float step = TownGrass.Square / n;   // one clump in each little square, somewhere in it
            for (int a = 0; a < n; a++) for (int b = 0; b < n; b++)
            {
                float x = (a + R()) * step, z = (b + R()) * step, wx = cx * TownGrass.Square + x, wz = cz * TownGrass.Square + z, ground, wild; uint keep = s;
                if (town != null) { if (!town.GrassAt(new Vector2(wx, wz), out ground, out wild)) continue; } else { ground = -0.045f; wild = 0f; }
                s = keep; foot = new Vector3(x, ground, z); float lush = Noise(wx * 0.31f, wz * 0.31f), patch = Noise(wx * 0.07f + 50f, wz * 0.07f);
                if (fill) Clump(Mathf.Lerp(0.075f, 0.21f, wild) * (0.6f + lush * 0.9f), 23, step * 0.75f, lush, 0.0055f, true);
                else Standing(wild, lush, patch, step);
            }
        }

        void Standing(float wild, float lush, float patch, float step)
        {
            // Long grass stands in drifts with low places between them; on a lawn only what the mower missed.
            float drift = Mathf.Clamp01((patch - 0.32f) * 3f); float tall = Mathf.Lerp(0.055f + 0.05f * lush, 0.14f + 0.24f * drift + 0.10f * lush, wild);
            Clump(tall, 11, step * 0.7f, lush, Mathf.Lerp(0.0045f, 0.006f, wild));
            float what = R();
            if (what < Mathf.Lerp(0.035f, 0.10f, wild)) { Move(step); Tussock(Mathf.Lerp(0.13f, 0.42f, wild) * (0.75f + R() * 0.5f), wild); }
            what = R();
            if (what < Mathf.Lerp(0.012f, 0.34f * drift + 0.04f, wild)) { Move(step); int k = 1 + (int)(R() * Mathf.Lerp(2f, 5f, wild)); for (int i = 0; i < k; i++) { Nudge(0.16f); StrawWithSeeds(Mathf.Lerp(0.20f, 0.58f, wild) * (0.75f + R() * 0.5f)); } }
            what = R(); float bloom = Mathf.Clamp01((lush - 0.45f) * 4f);
            if (what < 0.10f * bloom) { Move(step); Leaves(0.07f + R() * 0.05f); int k = 1 + (int)(R() * 3f); for (int i = 0; i < k; i++) { Nudge(0.07f); Flower(0.07f + R() * 0.10f + wild * 0.10f, R() < 0.2f ? Clock : Yellow, 0.019f); } }
            else if (what < 0.10f * bloom + 0.07f * (1f - patch)) { Move(step); int k = 2 + (int)(R() * 5f); for (int i = 0; i < k; i++) { Nudge(0.17f); Flower(0.05f + R() * 0.05f + wild * 0.12f, White, 0.011f); } }
            else if (what > 1f - 0.03f * wild * drift) { Move(step); Parsley(0.55f + R() * 0.3f); }
            else if (what > 0.955f) { Move(step); Stone(0.02f + R() * R() * 0.07f); }
            else if (what > 0.92f) { Move(step); Leaves(0.06f + R() * 0.07f); }
        }

        void Move(float step) { foot.x += (R() - 0.5f) * step * 0.5f; foot.z += (R() - 0.5f) * step * 0.5f; }
        void Nudge(float r) { foot.x += (R() - 0.5f) * r; foot.z += (R() - 0.5f) * r; }

        void Clump(float h, int blades, float wide, float lush, float half, bool thin = false)
        {
            Vector3 middle = foot; Color c = Color.Lerp(Deep, Fresh, Mathf.Clamp01(lush * 1.5f - 0.2f) * 0.7f + R() * 0.3f);
            for (int i = 0; i < blades; i++)
            {
                foot = new Vector3(middle.x + (R() - 0.5f) * 2f * wide, middle.y, middle.z + (R() - 0.5f) * 2f * wide); float a = R() * 6.2832f, tall = h * (0.55f + R() * 0.75f);
                Blade(a, tall, tall * (0.25f + R() * 0.6f), half * (0.7f + R() * 0.6f), R() < 0.09f ? Dry * (0.7f + R() * 0.3f) : c * (0.84f + R() * 0.32f), false, 1f, thin);
            }
            foot = middle;
        }

        void Tussock(float h, float wild)
        {
            Vector3 middle = foot; Color c = Color.Lerp(Deep, Fresh, R() * 0.5f); int n = 20 + (int)(R() * 14f);
            for (int i = 0; i < n; i++)
            {
                float a = R() * 6.2832f, r = R() * h * 0.22f; foot = middle + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r); float tall = h * (0.55f + R() * 0.6f);
                Blade(a + (R() - 0.5f) * 0.8f, tall, tall * (0.3f + R() * 0.7f), 0.0035f + h * 0.006f, R() < 0.18f ? Dry * (0.65f + R() * 0.35f) : c * (0.8f + R() * 0.4f), false, 1f);
            }
            foot = middle;
        }

        void StrawWithSeeds(float h)
        {
            own = R(); float a = R() * 6.2832f, lean = h * (0.06f + R() * 0.22f); Color c = Color.Lerp(Straw, Stem, R() * 0.7f); Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), top = foot + dir * lean + Vector3.up * h;
            raw = true; Blade(a, h, lean, 0.0016f, c, true, 1f);
            Vector3 up = (dir * 0.35f + Vector3.up).normalized; float len = 0.05f + h * 0.12f; Color seed = Seed * (0.7f + R() * 0.35f);
            for (int k = 0; k < 6; k++)   // a loose ear of small husks, not one flat leaf
            {
                float q = R() * 6.2832f; var out_ = new Vector3(Mathf.Cos(q), 0f, Mathf.Sin(q)); Vector3 from = top - up * len * (0.75f - k * 0.16f);
                Diamond(from, (up + out_ * (0.5f - k * 0.07f)).normalized * len * 0.34f, new Vector3(-out_.z, 0f, out_.x) * (0.0016f + R() * 0.0012f), seed * (0.85f + R() * 0.3f));
            }
            raw = false;
        }

        void Flower(float h, Color c, float r)
        {
            raw = true; own = R(); float a = R() * 6.2832f, lean = h * R() * 0.3f; Blade(a, h, lean, 0.0014f, Stem, true, 1f);
            Disc(foot + new Vector3(Mathf.Cos(a) * lean, h, Mathf.Sin(a) * lean), r * (0.8f + R() * 0.4f), c * (0.88f + R() * 0.14f), 0.35f); raw = false;
        }

        /// <summary>Hundkex: a tall stalk that branches into flat white heads, as along every Swedish country road.</summary>
        void Parsley(float h)
        {
            raw = true; own = R(); Vector3 stalk = foot; Blade(R() * 6.2832f, h * 0.9f, 0.02f, 0.003f, Stem, true, 1f); int n = 4 + (int)(R() * 4f);
            for (int i = 0; i < n; i++)
            {
                float a = i * 6.2832f / n + R(), out_ = 0.06f + R() * 0.12f; Vector3 from = stalk + Vector3.up * h * (0.55f + R() * 0.2f), to = stalk + new Vector3(Mathf.Cos(a) * out_, h * (0.88f + R() * 0.16f), Mathf.Sin(a) * out_), side = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)) * 0.0016f;
                int v = Pos.Count; Vert(from, side, Vector3.up, Stem, 0.7f); Vert(from, -side, Vector3.up, Stem, 0.7f); Vert(to, Vector3.zero, Vector3.up, Stem, 1f); Tri.Add(v); Tri.Add(v + 1); Tri.Add(v + 2);
                for (int k = 0; k < 4; k++) Disc(to + new Vector3(R() - 0.5f, (R() - 0.5f) * 0.3f, R() - 0.5f) * 0.05f, 0.010f + R() * 0.008f, White * (0.86f + R() * 0.14f), 0.3f);
            }
            raw = false;
        }

        /// <summary>Broad leaves flat on the ground: dandelion, plantain.</summary>
        void Leaves(float r)
        {
            raw = true; own = R(); int n = 5 + (int)(R() * 4f); float turn = R() * 6.2832f;
            for (int i = 0; i < n; i++)
            {
                float a = turn + i * 6.2832f / n + (R() - 0.5f) * 0.5f, len = r * (0.7f + R() * 0.5f); Vector3 dir = new Vector3(Mathf.Cos(a), 0.25f + R() * 0.45f, Mathf.Sin(a)).normalized;
                Diamond(foot + Vector3.up * 0.008f, dir * len, new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)) * len * 0.19f, Leaf * (0.85f + R() * 0.45f));
            }
            raw = false;
        }

        void Stone(float r)
        {
            raw = true; own = R(); Color c = Grit * (0.75f + R() * 0.45f); int v = Pos.Count; float turn = R() * 6.2832f; const int n = 6; Vector3 top = foot + new Vector3((R() - 0.5f) * r * 0.5f, r * (0.5f + R() * 0.3f), (R() - 0.5f) * r * 0.5f);
            Vert(top, Vector3.zero, Vector3.up, c, 1f, 0f);
            for (int ring = 0; ring < 2; ring++) for (int i = 0; i < n; i++)
            {
                float a = turn + i * 6.2832f / n, q = r * (ring == 0 ? 0.68f : 1f) * (0.8f + R() * 0.35f); var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vert(foot + d * q + Vector3.up * (ring == 0 ? r * (0.38f + R() * 0.15f) : -0.01f), Vector3.zero, (d + Vector3.up * (ring == 0 ? 0.9f : 0.15f)).normalized, c * (0.92f + R() * 0.16f), ring == 0 ? 0.9f : 0.2f, 0f);
            }
            for (int i = 0; i < n; i++) { int p = v + 1 + i, q = v + 1 + (i + 1) % n; Tri.Add(v); Tri.Add(q); Tri.Add(p); Tri.Add(p); Tri.Add(q); Tri.Add(q + n); Tri.Add(p); Tri.Add(q + n); Tri.Add(p + n); }
            raw = false;
        }

        // ---- the pieces

        void Vert(Vector3 p, Vector3 side, Vector3 normal, Color c, float up, float sway = 1f)
        {
            Pos.Add(p); Side.Add(new Vector4(side.x, side.y, side.z, sway)); Nor.Add(normal); Root.Add(new Vector4(foot.x, foot.z, foot.y, own * 0.99f + (raw ? 2f : 0f)));
            Col.Add(new Color32(Byte(c.r), Byte(c.g), Byte(c.b), Byte(up * 2f)));
        }
        static byte Byte(float f) { return (byte)Mathf.Clamp(f * 127.5f, 0f, 255f); }   // colours up to 2

        void Blade(float angle, float h, float lean, float half, Color c, bool keepOwn, float top, bool thin = false)
        {
            if (!keepOwn) own = R();
            Vector3 dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)), side = new Vector3(-dir.z, 0f, dir.x) * half, n = (Vector3.up * 1.0f + dir * 0.45f).normalized, mid = foot + dir * lean * 0.3f + Vector3.up * h * 0.58f; int v = Pos.Count;
            Vector3 nl = (n - side / half * 0.3f).normalized, nr = (n + side / half * 0.3f).normalized;
            if (thin) { Vert(foot, -side, nl, c, 0f); Vert(foot, side, nr, c, 0f); Vert(foot + dir * lean + Vector3.up * h, Vector3.zero, n, c, top); Tri.Add(v); Tri.Add(v + 2); Tri.Add(v + 1); return; }   // short ones: one triangle will do
            Vert(foot, -side, nl, c, 0f); Vert(foot, side, nr, c, 0f); Vert(mid, -side * 0.8f, nl, c, 0.6f); Vert(mid, side * 0.8f, nr, c, 0.6f); Vert(foot + dir * lean + Vector3.up * h, Vector3.zero, n, c, top);
            Tri.Add(v); Tri.Add(v + 2); Tri.Add(v + 1); Tri.Add(v + 1); Tri.Add(v + 2); Tri.Add(v + 3); Tri.Add(v + 2); Tri.Add(v + 4); Tri.Add(v + 3);
        }

        void Diamond(Vector3 from, Vector3 along, Vector3 side, Color c)
        {
            int v = Pos.Count; Vector3 n = Vector3.up; Vert(from, Vector3.zero, n, c, 0.6f); Vert(from + along * 0.45f, -side, n, c, 0.85f); Vert(from + along * 0.45f, side, n, c, 0.85f); Vert(from + along, Vector3.zero, n, c, 1f);
            Tri.Add(v); Tri.Add(v + 1); Tri.Add(v + 2); Tri.Add(v + 2); Tri.Add(v + 1); Tri.Add(v + 3);
        }

        void Disc(Vector3 at, float r, Color c, float tilt)
        {
            int v = Pos.Count; Vector3 n = new Vector3((R() - 0.5f) * tilt, 1f, (R() - 0.5f) * tilt).normalized, x = Vector3.Cross(n, Vector3.forward).normalized, y = Vector3.Cross(n, x); const int sides = 6;
            Vert(at + Vector3.up * r * 0.25f, Vector3.zero, n, c * 0.93f, 1f); for (int i = 0; i < sides; i++) { float a = i * 6.2832f / sides; Vert(at, (x * Mathf.Cos(a) + y * Mathf.Sin(a)) * r, n, c, 1f); }
            for (int i = 0; i < sides; i++) { Tri.Add(v); Tri.Add(v + 1 + i); Tri.Add(v + 1 + (i + 1) % sides); }
        }
    }
}
