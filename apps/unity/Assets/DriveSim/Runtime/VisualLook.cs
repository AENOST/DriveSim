// Shared procedural art assets. No imported models, shaders or textures.
// Unit meshes are centred and never add colliders; surface UVs are in world metres.
using System.Collections.Generic;
using UnityEngine;

namespace DriveSim.Game
{
    public static class VisualLook
    {
        public static readonly Color LearnerPaint = new Color(0.035f, 0.39f, 0.82f);
        public static readonly Color Graphite = new Color(0.075f, 0.105f, 0.15f);
        public static readonly Color Glass = new Color(0.12f, 0.20f, 0.27f);
        public static readonly Color Alloy = new Color(0.68f, 0.74f, 0.80f);
        static Texture2D asphalt, paving, setts, island;
        static Mesh chamfer, ellipsoid, wheelRing;

        // 512 px (was 256) for the asphalt and paving: about 1 cm a pixel, enough for stones, cracks and slab joints to
        // read from the driver's seat (Kirill, 2026-12-22: "make the asphalt more detailed").
        // Since 2027-01-02 photographs (Poly Haven, CC0); the drawn ones are what is left if those are missing.
        public static Texture2D Asphalt { get { if (asphalt == null) asphalt = LookMat.Ground("asphalt") ?? Surface(512, 0); return asphalt; } }
        public static Texture2D Paving { get { if (paving == null) paving = LookMat.Ground("paving") ?? Surface(512, 1); return paving; } }
        public static Texture2D Setts { get { if (setts == null) setts = LookMat.Ground("setts") ?? Paving; return setts; } }

        /// <summary>A photograph covers as many metres as it did in reality, whatever the mesh's own picture size is.</summary>
        public static void Scale(Material m, float meshTileMetres)
        {
            string n = m.mainTexture != null ? m.mainTexture.name : ""; float real = n == "asphalt" ? 4f : n == "paving" ? 1.8f : n == "setts" ? 2f : 0f;
            if (real > 0f) m.mainTextureScale = Vector2.one * (meshTileMetres / real);
        }
        public static Texture2D Island { get { if (island == null) island = Surface(256, 2); return island; } }

        public static Vector2[] PlanarUV(IList<Vector3> vertices, float tileMetres)
        {
            var uv = new Vector2[vertices.Count];
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(vertices[i].x / tileMetres, vertices[i].z / tileMetres);
            return uv;
        }

        // Mipped, low-contrast aggregate, paving joints and island grain. All periods are integral, so tiles join.
        // RGB multipliers preserve the material's own colour; one shared 256 px texture per surface.
        static Texture2D Surface(int size, int kind)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGB24, true)
            {
                name = kind == 0 ? "DriveSim asphalt" : kind == 1 ? "DriveSim paving" : "DriveSim island",
                wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4,
                hideFlags = HideFlags.DontSave
            };
            var rng = new System.Random(2147 + kind);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size, v = y / (float)size;
                    float broad = Mathf.Sin(2f * Mathf.PI * (u * 2f + v)) * Mathf.Sin(2f * Mathf.PI * (v * 3f - u));
                    float grain = (float)rng.NextDouble() - 0.5f;
                    float value = kind == 0 ? 0.91f + broad * 0.027f + grain * 0.09f : 0.91f + broad * 0.035f + grain * 0.07f;
                    if (kind == 1)
                    {
                        // 8 x 8 concrete slabs (30 cm on a 2.4 m tile), offset on alternate rows, each its own shade.
                        float row = v * 8f, col = u * 8f + ((Mathf.FloorToInt(row) & 1) == 1 ? 0.5f : 0f);
                        float fx = Mathf.Repeat(col, 1f), fy = Mathf.Repeat(row, 1f);
                        int sx = Mathf.FloorToInt(Mathf.Repeat(col, 8f)), sy = Mathf.FloorToInt(row);
                        value += (Hash01(sx, sy, 7) - 0.5f) * 0.10f;
                        if (Mathf.Min(Mathf.Min(fx, 1f - fx), Mathf.Min(fy, 1f - fy)) < 0.035f) value -= 0.17f;
                    }
                    if (kind == 0 && grain > 0.47f) value += 0.10f;   // the odd light stone in the aggregate
                    if (kind == 2) value += Mathf.Sin(2f * Mathf.PI * (u * 7f - v * 5f)) * 0.024f;
                    float n = Mathf.Clamp01(value);
                    pixels[y * size + x] = new Color(n, n, n, 1f);
                }
            if (kind == 0) Wear(pixels, size, rng);
            LookMat.AddRelief(tex, pixels, size, kind == 1 ? 5f : 1.8f);
            tex.SetPixels(pixels); tex.Apply(true, true);
            return tex;
        }

        static float Hash01(int x, int y, int salt) { unchecked { uint h = (uint)(x * 73856093 ^ y * 19349663 ^ salt * 83492791); h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15; return (h & 0xffffff) / 16777216f; } }

        /// <summary>Asphalt that has seen some winters: a couple of darker repair patches and thin cracks. Drawn with
        /// wrap-around, so the texture still tiles; kept faint, because it repeats every tile.</summary>
        static void Wear(Color[] px, int size, System.Random rng)
        {
            System.Action<int, int, float> darken = (x, y, by) =>
            {
                int i = ((y % size + size) % size) * size + ((x % size + size) % size);
                float n = Mathf.Max(0f, px[i].r - by); px[i] = new Color(n, n, n, 1f);
            };
            for (int k = 0; k < 2; k++)   // patches
            {
                int x0 = rng.Next(size), y0 = rng.Next(size), w = size / 8 + rng.Next(size / 6), h = size / 10 + rng.Next(size / 5);
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) darken(x0 + x, y0 + y, 0.045f);
            }
            for (int k = 0; k < 6; k++)   // cracks: short wandering lines
            {
                float x = rng.Next(size), y = rng.Next(size), a = (float)(rng.NextDouble() * Mathf.PI * 2);
                int len = size / 8 + rng.Next(size / 4);
                for (int s = 0; s < len; s++)
                {
                    a += ((float)rng.NextDouble() - 0.5f) * 0.6f;
                    x += Mathf.Cos(a); y += Mathf.Sin(a);
                    darken((int)x, (int)y, 0.22f);
                }
            }
        }

        public static void Matte(Material material, float gloss = 0.08f)
        {
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", gloss);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", gloss);
        }

        // Small cached meshes used instead of the high-poly default sphere and sharp-edged boxes.
        public static Mesh ChamferedBox { get { if (chamfer == null) chamfer = BevelBox(); return chamfer; } }
        public static Mesh FacetedSphere { get { if (ellipsoid == null) ellipsoid = Sphere(); return ellipsoid; } }
        public static Mesh SteeringRing { get { if (wheelRing == null) wheelRing = Torus(); return wheelRing; } }

        static Mesh BevelBox()
        {
            var b = new MeshFaces("DriveSim chamfered unit box");
            Vector2[] corners = { new Vector2(-0.4f, -0.5f), new Vector2(0.4f, -0.5f), new Vector2(0.5f, -0.4f),
                new Vector2(0.5f, 0.4f), new Vector2(0.4f, 0.5f), new Vector2(-0.4f, 0.5f),
                new Vector2(-0.5f, 0.4f), new Vector2(-0.5f, -0.4f) };
            float[] height = { -0.5f, -0.38f, 0.38f, 0.5f };
            float[] width = { 0.84f, 1f, 1f, 0.84f };
            Vector3[,] ring = new Vector3[4, 8];
            for (int i = 0; i < 4; i++) for (int j = 0; j < 8; j++)
                ring[i, j] = new Vector3(corners[j].x * width[i], height[i], corners[j].y * width[i]);
            for (int j = 0; j < 8; j++)
            {
                int k = (j + 1) % 8;
                b.Outward(new Vector3(0, -0.5f, 0), ring[0, j], ring[0, k], Vector3.zero);
                b.Outward(new Vector3(0, 0.5f, 0), ring[3, j], ring[3, k], Vector3.zero);
                for (int i = 0; i < 3; i++)
                { b.Outward(ring[i, j], ring[i, k], ring[i + 1, k], Vector3.zero); b.Outward(ring[i, j], ring[i + 1, k], ring[i + 1, j], Vector3.zero); }
            }
            return b.Build();
        }

        static Mesh Sphere()
        {
            const int n = 10, rows = 4;
            var b = new MeshFaces("DriveSim faceted unit sphere");
            Vector3[,] ring = new Vector3[rows, n];
            for (int i = 0; i < rows; i++)
            {
                float a = Mathf.Lerp(-Mathf.PI / 3f, Mathf.PI / 3f, i / (float)(rows - 1));
                for (int j = 0; j < n; j++)
                {
                    float t = j * Mathf.PI * 2f / n;
                    ring[i, j] = new Vector3(Mathf.Cos(t) * Mathf.Cos(a), Mathf.Sin(a), Mathf.Sin(t) * Mathf.Cos(a)) * 0.5f;
                }
            }
            for (int j = 0; j < n; j++)
            {
                int k = (j + 1) % n;
                b.Outward(Vector3.down * 0.5f, ring[0, j], ring[0, k], Vector3.zero);
                b.Outward(Vector3.up * 0.5f, ring[rows - 1, j], ring[rows - 1, k], Vector3.zero);
                for (int i = 0; i < rows - 1; i++)
                { b.Outward(ring[i, j], ring[i, k], ring[i + 1, k], Vector3.zero); b.Outward(ring[i, j], ring[i + 1, k], ring[i + 1, j], Vector3.zero); }
            }
            return b.Build();
        }

        // A 24-segment steering rim, one renderer rather than twenty overlapping boxes.
        static Mesh Torus()
        {
            const int n = 24, sides = 6;
            const float radius = 0.185f, thickness = 0.017f;
            var b = new MeshFaces("DriveSim steering rim");
            for (int i = 0; i < n; i++)
                for (int j = 0; j < sides; j++)
                {
                    float a = i * 2f * Mathf.PI / n, a1 = (i + 1) * 2f * Mathf.PI / n;
                    float t = j * 2f * Mathf.PI / sides, t1 = (j + 1) * 2f * Mathf.PI / sides;
                    Vector3 p = RingPoint(a, t, radius, thickness), q = RingPoint(a1, t, radius, thickness),
                        r = RingPoint(a1, t1, radius, thickness), s = RingPoint(a, t1, radius, thickness);
                    Vector3 centre = new Vector3(Mathf.Cos((a + a1) * 0.5f), Mathf.Sin((a + a1) * 0.5f), 0) * radius;
                    b.Outward(p, q, r, centre); b.Outward(p, r, s, centre);
                }
            return b.Build();
        }
        static Vector3 RingPoint(float a, float t, float radius, float thickness)
        {
            float r = radius + Mathf.Cos(t) * thickness;
            return new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, Mathf.Sin(t) * thickness);
        }

        sealed class MeshFaces
        {
            readonly string name;
            readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<int> indices = new List<int>();
            public MeshFaces(string name) { this.name = name; }
            public void Outward(Vector3 a, Vector3 b, Vector3 c, Vector3 interior)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3f - interior) < 0f)
                { Vector3 swap = b; b = c; c = swap; }
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                indices.Add(i); indices.Add(i + 1); indices.Add(i + 2);
            }
            public Mesh Build()
            {
                var m = new Mesh { name = name, hideFlags = HideFlags.DontSave };
                m.SetVertices(vertices); m.SetTriangles(indices, 0); m.RecalculateNormals(); m.RecalculateBounds();
                return m;
            }
        }
    }
}
