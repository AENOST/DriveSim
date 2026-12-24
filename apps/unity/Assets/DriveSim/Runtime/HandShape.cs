// A human hand, built in code (Kirill, 2026-12-24: "maybe add ... my own hand as well, so you can see when you steer").
// Its form is a distance field - tapered bones with flesh blended over them, which is what makes it look grown and not
// assembled - turned into one smooth mesh, skinned to seventeen joints so that it can close round a steering wheel and
// open again. The skin (knuckles, creases, nails) is painted on it in code too. No assets, nothing downloaded.
//
// The hand's own axes, for a LEFT hand: +z the way the fingers point, +y the thumb's side, +x out of the palm. The origin
// is the middle of whatever the hand is closed round. A right hand is the same one mirrored in x.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriveSim.Game
{
    public static class HandShape
    {
        /// <summary>The bar the hand is shaped to close round, radius in metres, and how it lies: it crosses the palm
        /// slantwise, as anything held does.</summary>
        public const float Bar = 0.0182f, Slant = 27f;

        // ---- LOOK: the Visual lane (Gemini) may change anything between here and END LOOK. Rules: docs/agents/figures.md
        static readonly Color Skin = new Color(0.86f, 0.665f, 0.555f), Flushed = new Color(0.85f, 0.565f, 0.475f), Nail = new Color(0.92f, 0.72f, 0.65f), NailTip = new Color(0.95f, 0.89f, 0.84f);
        // ---- END LOOK

        // Joints: 0 the palm, 1 the forearm's end, 2-13 the four fingers from the index (three each), 14-16 the thumb.
        public const int Joints = 17, Palm = 0, Fore = 1, Thumb = 14;
        static readonly int[] Parent = { -1, 0, 0, 2, 3, 0, 5, 6, 0, 8, 9, 0, 11, 12, 0, 14, 15 };

        // Index, middle, ring, little: where the knuckle is, the three bones' lengths, the radius at each end of them.
        static readonly Vector3[] Knuckle = { new Vector3(-0.0325f, 0.030f, 0.016f), new Vector3(-0.0345f, 0.0095f, 0.015f), new Vector3(-0.0335f, -0.0110f, 0.007f), new Vector3(-0.0315f, -0.0300f, -0.006f) };
        static readonly float[][] Long = { new[] { 0.044f, 0.026f, 0.019f }, new[] { 0.048f, 0.030f, 0.020f }, new[] { 0.044f, 0.028f, 0.020f }, new[] { 0.035f, 0.021f, 0.018f } };
        static readonly float[][] Thick = { new[] { 0.0105f, 0.0091f, 0.0082f, 0.0068f }, new[] { 0.0107f, 0.0094f, 0.0084f, 0.0070f }, new[] { 0.0102f, 0.0088f, 0.0080f, 0.0066f }, new[] { 0.0090f, 0.0077f, 0.0070f, 0.0059f } };
        static readonly float[] Relaxed = { 14f, 20f, 12f };   // how far each joint is bent in the pose the mesh is made in
        static readonly Vector3 Wrist = new Vector3(-0.036f, -0.002f, -0.078f);

        // The thumb lies along the bar, on the near side of it.
        static readonly Vector3[] ThumbAt = { new Vector3(-0.024f, 0.014f, -0.058f), Along(-0.004f, 0.036f, -0.0315f), Along(0.0065f, 0.065f, -0.0285f), Along(0.0115f, 0.090f, -0.0262f) };
        static readonly float[] ThumbThick = { 0.0145f, 0.0118f, 0.0104f, 0.0082f };

        static Vector3 Along(float x, float along, float z) { return Quaternion.Euler(Slant, 0f, 0f) * new Vector3(x, along, z); }

        struct Bone { public Vector3 A, B; public float Ra, Rb; public int Joint; }

        static Bone[] flesh; static int fleshPalm;         // the first fleshPalm of them make the palm, wrist and forearm
        static Vector3[] at;                               // the joints, in the pose the mesh is made in
        static readonly Mesh[] meshes = new Mesh[2];
        static float[][] grip;                             // per finger: the three bends that close it round the bar
        static Material material;

        // ---- the bones

        static void Lay()
        {
            if (flesh != null) return;
            at = new Vector3[Joints]; var f = new List<Bone>();
            at[Palm] = Wrist; at[Fore] = Wrist;
            System.Action<Vector3, Vector3, float, float, int> add = (a, b, ra, rb, j) => f.Add(new Bone { A = a, B = b, Ra = ra, Rb = rb, Joint = j });
            for (int i = 0; i < 4; i++) add(Vector3.Lerp(Wrist, Knuckle[i], 0.12f) + new Vector3(0.002f, 0f, 0f), Knuckle[i] + new Vector3(0.0015f, 0f, -0.002f), 0.0135f, Thick[i][0] + 0.0012f, Palm);
            add(new Vector3(-0.030f, 0.012f, -0.062f), Vector3.Lerp(ThumbAt[0], ThumbAt[1], 0.75f), 0.0165f, 0.0130f, Palm);   // the ball of the thumb
            add(new Vector3(-0.027f, -0.017f, -0.058f), Knuckle[3] + new Vector3(0.006f, 0.001f, -0.012f), 0.0150f, 0.0110f, Palm);   // the heel, on the little finger's side
            for (int e = -1; e <= 1; e += 2)   // the wrist is wider than it is thick
                add(Wrist + new Vector3(0f, e * 0.0095f, 0.010f), Wrist + new Vector3(0f, e * 0.0105f, -0.085f), 0.0165f, 0.0185f, Fore);
            fleshPalm = f.Count;
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = Knuckle[i]; float bend = 0f;
                for (int k = 0; k < 3; k++)
                {
                    int j = 2 + i * 3 + k; at[j] = p; bend += Relaxed[k];
                    Vector3 q = p + Towards(bend) * Long[i][k];
                    add(p, q, Thick[i][k], Thick[i][k + 1], j); p = q;
                }
            }
            for (int k = 0; k < 3; k++) { at[Thumb + k] = ThumbAt[k]; add(ThumbAt[k], ThumbAt[k + 1], ThumbThick[k], ThumbThick[k + 1], Thumb + k); }
            grip = new float[4][];
            for (int i = 0; i < 4; i++) grip[i] = Close(i);
            flesh = f.ToArray();
        }

        /// <summary>The way a finger bone points when bent this much: from ahead towards the palm.</summary>
        static Vector3 Towards(float bend) { return new Vector3(Mathf.Sin(bend * Mathf.Deg2Rad), 0f, Mathf.Cos(bend * Mathf.Deg2Rad)); }

        /// <summary>Bend a finger joint by joint until each bone touches the bar.</summary>
        static float[] Close(int finger)
        {
            Vector3 p = Knuckle[finger]; Vector3 bar = new Vector3(0f, p.y, p.y * Mathf.Tan(Slant * Mathf.Deg2Rad));
            var bends = new float[3]; float bend = 0f;
            for (int k = 0; k < 3; k++)
            {
                float r = Bar + Thick[finger][k + 1] - 0.0012f, from = bend; const float most = 100f;
                while (bend - from < most)
                {
                    Vector3 q = p + Towards(bend + 1f) * Long[finger][k];
                    float t = Mathf.Clamp01(Vector3.Dot(bar - p, q - p) / (q - p).sqrMagnitude);
                    if ((p + (q - p) * t - bar).magnitude < r && t > 0f) break;
                    bend += 1f;
                }
                bends[k] = bend - from; p += Towards(bend) * Long[finger][k];
            }
            return bends;
        }

        // ---- the flesh

        static float Cone(ref Bone b, Vector3 p)
        {
            Vector3 d = b.B - b.A, o = p - b.A; float t = Mathf.Clamp01((o.x * d.x + o.y * d.y + o.z * d.z) / d.sqrMagnitude);
            float x = o.x - d.x * t, y = o.y - d.y * t, z = o.z - d.z * t;
            return Mathf.Sqrt(x * x + y * y + z * z) - (b.Ra + (b.Rb - b.Ra) * t);
        }

        static float Blend(float a, float b, float k)
        {
            float h = Mathf.Max(k - Mathf.Abs(a - b), 0f) / k;
            return Mathf.Min(a, b) - h * h * k * 0.25f;
        }

        /// <summary>How far p is from the skin; negative inside. The palm is one blended mass, each finger another; a finger
        /// blends into the palm but never into its neighbour.</summary>
        static float Skinward(Vector3 p)
        {
            float palm = 1f; for (int i = 0; i < fleshPalm; i++) palm = Blend(palm, Cone(ref flesh[i], p), 0.014f);
            float all = palm;
            for (int f = 0; f < 5; f++)
            {
                int k = fleshPalm + f * 3;
                float d = Blend(Blend(Cone(ref flesh[k], p), Cone(ref flesh[k + 1], p), 0.003f), Cone(ref flesh[k + 2], p), 0.003f);
                all = Mathf.Min(all, Blend(palm, d, f == 4 ? 0.013f : 0.009f));
            }
            return all;
        }

        static Mesh Make(bool right)
        {
            Lay();
            float cell = Application.isMobilePlatform ? 0.0042f : 0.0026f;
            Vector3 min = Vector3.one, max = -Vector3.one;
            foreach (var b in flesh) { float r = Mathf.Max(b.Ra, b.Rb) + 0.008f; min = Vector3.Min(min, Vector3.Min(b.A, b.B) - Vector3.one * r); max = Vector3.Max(max, Vector3.Max(b.A, b.B) + Vector3.one * r); }
            int nx = Mathf.CeilToInt((max.x - min.x) / cell) + 1, ny = Mathf.CeilToInt((max.y - min.y) / cell) + 1, nz = Mathf.CeilToInt((max.z - min.z) / cell) + 1;
            var d = new float[nx * ny * nz];
            System.Func<int, int, int, int> id = (x, y, z) => x + nx * (y + ny * z);
            // Most of the box is air: ask at the middle of a block first, and only look closer where the skin can be.
            const int B = 5; float reach = cell * B * 0.9f;
            for (int bz = 0; bz < nz; bz += B) for (int by = 0; by < ny; by += B) for (int bx = 0; bx < nx; bx += B)
            {
                float mid = Skinward(min + new Vector3(bx + (B - 1) * 0.5f, by + (B - 1) * 0.5f, bz + (B - 1) * 0.5f) * cell);
                bool near = Mathf.Abs(mid) < reach + 0.004f;
                for (int z = bz; z < Mathf.Min(nz, bz + B); z++) for (int y = by; y < Mathf.Min(ny, by + B); y++) for (int x = bx; x < Mathf.Min(nx, bx + B); x++)
                    d[id(x, y, z)] = near ? Skinward(min + new Vector3(x, y, z) * cell) : mid;
            }
            // One vertex in every cell the skin passes through, at the middle of where it crosses the cell's edges.
            var v = new List<Vector3>(); var which = new int[d.Length];
            var corner = new float[8];
            for (int z = 0; z + 1 < nz; z++) for (int y = 0; y + 1 < ny; y++) for (int x = 0; x + 1 < nx; x++)
            {
                int inside = 0;
                for (int c = 0; c < 8; c++) { corner[c] = d[id(x + (c & 1), y + (c >> 1 & 1), z + (c >> 2))]; if (corner[c] < 0f) inside++; }
                if (inside == 0 || inside == 8) { which[id(x, y, z)] = -1; continue; }
                Vector3 sum = Vector3.zero; int n = 0;
                for (int a = 0; a < 8; a++) for (int axis = 1; axis < 8; axis <<= 1)
                {
                    int b = a | axis; if (b == a || corner[a] < 0f == corner[b] < 0f) continue;
                    float t = corner[a] / (corner[a] - corner[b]);
                    sum += Vector3.Lerp(new Vector3(a & 1, a >> 1 & 1, a >> 2), new Vector3(b & 1, b >> 1 & 1, b >> 2), t); n++;
                }
                which[id(x, y, z)] = v.Count; v.Add(min + (new Vector3(x, y, z) + sum / n) * cell);
            }
            var tri = new List<int>();
            for (int z = 1; z + 1 < nz; z++) for (int y = 1; y + 1 < ny; y++) for (int x = 1; x + 1 < nx; x++)
            {
                bool here = d[id(x, y, z)] < 0f;
                for (int axis = 0; axis < 3; axis++)
                {
                    if (here == d[axis == 0 ? id(x + 1, y, z) : axis == 1 ? id(x, y + 1, z) : id(x, y, z + 1)] < 0f) continue;
                    int a = which[id(x, y, z)], b, c, e;
                    if (axis == 0) { b = which[id(x, y - 1, z)]; c = which[id(x, y - 1, z - 1)]; e = which[id(x, y, z - 1)]; }
                    else if (axis == 1) { b = which[id(x, y, z - 1)]; c = which[id(x - 1, y, z - 1)]; e = which[id(x - 1, y, z)]; }
                    else { b = which[id(x - 1, y, z)]; c = which[id(x - 1, y - 1, z)]; e = which[id(x, y - 1, z)]; }
                    if (here == right) tri.AddRange(new[] { a, c, b, a, e, c }); else tri.AddRange(new[] { a, b, c, a, c, e });
                }
            }

            int count = v.Count; var normal = new Vector3[count]; var uv = new Vector2[count]; var weight = new BoneWeight[count]; const float h = 0.0007f;
            for (int i = 0; i < count; i++)
            {
                Vector3 p = v[i];
                Vector3 g = new Vector3(Skinward(p + Vector3.right * h) - Skinward(p - Vector3.right * h), Skinward(p + Vector3.up * h) - Skinward(p - Vector3.up * h), Skinward(p + Vector3.forward * h) - Skinward(p - Vector3.forward * h)) * 1000f; g = g.normalized;
                p -= g * Skinward(p);   // exactly onto the skin
                uv[i] = OnPicture(p, g.x > 0f); weight[i] = Hold(p);
                if (right) { p.x = -p.x; g.x = -g.x; }
                v[i] = p; normal[i] = g;
            }
            var bind = new Matrix4x4[Joints];
            for (int j = 0; j < Joints; j++) bind[j] = Matrix4x4.TRS(-Side(at[j], right), Quaternion.identity, Vector3.one);
            var m = new Mesh { name = right ? "right hand" : "left hand", hideFlags = HideFlags.DontSave };
            m.vertices = v.ToArray(); m.normals = normal; m.uv = uv; m.triangles = tri.ToArray(); m.boneWeights = weight; m.bindposes = bind;
            m.RecalculateBounds();
            return m;
        }

        static Vector3 Side(Vector3 p, bool right) { return right ? new Vector3(-p.x, p.y, p.z) : p; }

        /// <summary>Which joints a spot on the skin follows: the bones of its own finger and the palm, the nearest most.</summary>
        static BoneWeight Hold(Vector3 p)
        {
            float palm = 1f; for (int i = 0; i < fleshPalm; i++) palm = Mathf.Min(palm, Cone(ref flesh[i], p));
            int finger = 0; float best = 1f; var d = new float[3];
            for (int f = 0; f < 5; f++) for (int k = 0; k < 3; k++) { float c = Cone(ref flesh[fleshPalm + f * 3 + k], p); if (c < best) { best = c; finger = f; } }
            float nearest = Mathf.Min(palm, best), all = 0f; var w = new float[4];
            for (int k = 0; k < 3; k++) { d[k] = Cone(ref flesh[fleshPalm + finger * 3 + k], p); w[k] = Mathf.Exp((nearest - d[k]) / 0.0022f); all += w[k]; }
            w[3] = Mathf.Exp((nearest - palm) / 0.0022f); all += w[3];
            for (int k = 0; k < 4; k++) w[k] /= all;
            // Behind the wrist it is the forearm that leads.
            float back = Mathf.Clamp01((Wrist.z + 0.012f - p.z) / 0.030f); back = back * back * (3f - 2f * back);
            int j = finger == 4 ? Thumb : 2 + finger * 3;
            if (back > 0f) return back > 0.5f ? new BoneWeight { boneIndex0 = Fore, weight0 = back, boneIndex1 = Palm, weight1 = 1f - back } : new BoneWeight { boneIndex0 = Palm, weight0 = 1f - back, boneIndex1 = Fore, weight1 = back };
            // The heaviest first: a phone may be set to follow only two joints.
            var to = new[] { j, j + 1, j + 2, Palm }; System.Array.Sort(w, to); System.Array.Reverse(w); System.Array.Reverse(to);
            return new BoneWeight { boneIndex0 = to[0], weight0 = w[0], boneIndex1 = to[1], weight1 = w[1], boneIndex2 = to[2], weight2 = w[2], boneIndex3 = to[3], weight3 = w[3] };
        }

        // ---- the skin: a picture of the back of the hand beside one of the palm

        const int Size = 512; const float Y0 = -0.055f, Z0 = -0.175f, Metres = 0.30f;   // the back takes the left half, the palm the right

        static Vector2 OnPicture(Vector3 p, bool palmar) { return new Vector2((Mathf.Clamp(p.y - Y0, 0.001f, Metres * 0.5f - 0.001f) + (palmar ? Metres * 0.5f : 0f)) / Metres, (p.z - Z0) / Metres); }

        static float Spot(float d, float r) { return Mathf.Exp(-d * d / (r * r)); }

        /// <summary>The skin's picture; public so that a preview outside Unity can use the same one.</summary>
        public static Texture2D Picture()
        {
            Lay();
            var px = new Color[Size * Size];
            for (int row = 0; row < Size; row++) for (int col = 0; col < Size; col++)
            {
                bool palmar = col >= Size / 2; float y = Y0 + (col % (Size / 2) + 0.5f) / Size * Metres, z = Z0 + (row + 0.5f) / Size * Metres;
                float flush = palmar ? 0.35f : 0.05f, dark = 0f; Color nail = Skin; float onNail = 0f;
                for (int f = 0; f < 5; f++)
                {
                    int j = f == 4 ? Thumb : 2 + f * 3, b = fleshPalm + f * 3;
                    for (int k = 0; k < 3; k++)
                    {
                        // Along and across this bone, as seen from the back.
                        Vector2 a = new Vector2(at[j + k].y, at[j + k].z), e = new Vector2(flesh[b + k].B.y, flesh[b + k].B.z), way = (e - a).normalized, o = new Vector2(y, z) - a;
                        float s = Vector2.Dot(o, way), t = o.x * way.y - o.y * way.x, len = (e - a).magnitude, r = flesh[b + k].Ra;
                        if (Mathf.Abs(t) > r * 1.5f || s < -0.03f || s > len + 0.03f) continue;
                        float over = Mathf.Exp(-Mathf.Pow(t / (r * 0.9f), 4f));
                        if (k > 0 || f == 4) { flush += 0.42f * Spot(s, 0.006f) * over; for (int c = -1; c <= 1; c++) dark += (palmar ? 0.10f : 0.075f) * Spot(s - c * 0.0026f + Mathf.Abs(t) * 0.12f * c, 0.00065f) * over; }
                        else flush += (palmar ? 0f : 0.50f) * Spot((o - new Vector2(0f, -0.002f)).magnitude, 0.009f);
                        if (k < 2) continue;
                        flush += 0.45f * Spot(s - len, 0.009f) * over;   // fingertips are redder
                        if (palmar) continue;
                        float half = r * 0.68f, u = Mathf.Abs(t) / half, l = (s - (len - 0.0072f)) / (r * 0.82f);   // the nail
                        float edge = Mathf.Pow(u, 4f) + Mathf.Pow(Mathf.Abs(l), l < 0f ? 2.6f : 3.4f);
                        if (edge < 1.35f) { float inNail = Mathf.Clamp01((1.10f - edge) * 6f); onNail = Mathf.Max(onNail, inNail); nail = Color.Lerp(Nail, NailTip, Mathf.Max(Mathf.Clamp01((l - 0.66f) * 9f), 0.35f * Mathf.Clamp01((-l - 0.55f) * 4f))); dark += 0.10f * Spot(edge - 1.14f, 0.12f); }
                    }
                }
                if (palmar)   // the lines of the palm
                {
                    dark += 0.11f * Spot(z - (-0.012f - 0.35f * (y - 0.012f) + 6f * (y - 0.012f) * (y - 0.012f)), 0.0009f) * Spot(y, 0.045f);
                    dark += 0.11f * Spot(y - (-0.004f + 9f * (z + 0.02f) * (z + 0.02f)), 0.0009f) * Spot(z + 0.035f, 0.032f);
                }
                else for (int f = 0; f < 4; f++)   // tendons, hardly there
                {
                    Vector2 a = new Vector2(Wrist.y, Wrist.z), e = new Vector2(Knuckle[f].y, Knuckle[f].z), way = (e - a).normalized, o = new Vector2(y, z) - a;
                    float s = Vector2.Dot(o, way) / (e - a).magnitude; if (s > 0.25f && s < 0.95f) dark -= 0.030f * Spot(o.x * way.y - o.y * way.x, 0.0026f) * Mathf.Sin((s - 0.25f) / 0.7f * Mathf.PI);
                }
                float mottle = Mathf.PerlinNoise(y * 160f + 40f, z * 160f + 40f) - 0.5f, pores = Mathf.PerlinNoise(y * 1500f + 90f, z * 1500f + 90f) - 0.5f;
                Color c2 = Color.Lerp(Color.Lerp(Skin, Flushed, Mathf.Clamp01(flush + mottle * 0.35f)), nail, onNail);
                float shade = 1f - dark + (mottle * 0.05f + pores * 0.055f) * (1f - onNail);
                px[row * Size + col] = new Color(Mathf.Clamp01(c2.r * shade), Mathf.Clamp01(c2.g * shade), Mathf.Clamp01(c2.b * shade), 1f);
            }
            var tex = new Texture2D(Size, Size, TextureFormat.RGB24, true) { name = "grain Hand", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.DontSave };
            LookMat.AddRelief(tex, px, Size, 1.3f);
            tex.SetPixels(px); tex.Apply(true, true);
            return tex;
        }

        static Material SkinMaterial()
        {
            if (material != null) return material;
            Shader s = LookMat.Surface != null ? LookMat.Surface : Shader.Find(GraphicsSettings.currentRenderPipeline != null ? "Universal Render Pipeline/Lit" : "Standard");
            material = new Material(s) { name = "skin", hideFlags = HideFlags.DontSave, color = Color.white, mainTexture = Picture() };
            VisualLook.Matte(material, 0.34f); LookMat.Detail(material, 0.8f, 0.10f, 420f);
            return material;
        }

        // ---- a hand somebody can use

        /// <summary>One hand in the scene: where it is, how far it is closed, and which way the forearm leaves it.</summary>
        public sealed class Hand
        {
            public Transform Root; public readonly Transform[] Joint = new Transform[Joints]; readonly bool right;

            public Hand(Transform parent, bool right)
            {
                this.right = right; int i = right ? 1 : 0;
                if (meshes[i] == null) meshes[i] = Make(right);
                Root = new GameObject(right ? "right hand" : "left hand").transform; Root.SetParent(parent, false);
                for (int j = 0; j < Joints; j++)
                {
                    Joint[j] = new GameObject("joint " + j).transform; int p = Parent[j];
                    Joint[j].SetParent(p < 0 ? Root : Joint[p], false);
                    Joint[j].localPosition = Side(at[j] - (p < 0 ? Vector3.zero : at[p]), right);
                }
                var skin = Root.gameObject.AddComponent<SkinnedMeshRenderer>();
                skin.sharedMesh = meshes[i]; skin.bones = Joint; skin.rootBone = Joint[Palm]; skin.sharedMaterial = SkinMaterial();
                skin.localBounds = new Bounds(Vector3.zero, Vector3.one * 0.5f); skin.updateWhenOffscreen = false; skin.skinnedMotionVectors = false;
                skin.shadowCastingMode = ShadowCastingMode.Off; skin.receiveShadows = false;   // as the rest of the cabin
                Close(1f);
            }

            /// <summary>Where the wrist is, in the parent's space.</summary>
            public Vector3 WristAt { get { return Root.localPosition + Root.localRotation * (Side(Wrist, right) * Root.localScale.x); } }

            /// <summary>1 = closed round the bar, 0 = open and relaxed. reach: how much the fingers stretch, as towards a stalk.</summary>
            public void Close(float closed, float reach = 0f)
            {
                float turn = right ? -1f : 1f;
                for (int f = 0; f < 4; f++) for (int k = 0; k < 3; k++)
                {
                    float open = Mathf.Lerp(Relaxed[k] + 6f, 3f, reach);
                    Joint[2 + f * 3 + k].localRotation = Quaternion.Euler(0f, turn * (Mathf.Lerp(open, grip[f][k], closed) - Relaxed[k]), 0f);
                }
                // The thumb lifts off the bar, back and up.
                Joint[Thumb].localRotation = Quaternion.Euler(-12f * (1f - closed), turn * -16f * (1f - closed), 0f);
                Joint[Thumb + 1].localRotation = Quaternion.Euler(0f, turn * -8f * (1f - closed), 0f);
            }

            /// <summary>Turn the forearm's end so that it runs towards elbow, given in the parent's space.</summary>
            public void Follow(Vector3 elbow)
            {
                Vector3 back = Quaternion.Inverse(Root.localRotation) * (elbow - WristAt);
                Joint[Fore].localRotation = Quaternion.FromToRotation(Vector3.back, back.normalized);
            }
        }
    }
}
