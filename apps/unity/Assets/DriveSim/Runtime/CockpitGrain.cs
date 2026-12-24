// The cabin's surfaces: leather grain, woven cloth, brushed metal, open-pored wood and carpet, as small textures made
// in code that multiply the material's own colour. ShapeSink lays them on in metres, so the grain is the same size on
// every part.
using UnityEngine;

namespace DriveSim.Game
{
    public enum Grain { None, Leather, Cloth, Brushed, Wood, Carpet }

    static class CockpitGrain
    {
        const int Size = 256;
        static readonly Texture2D[] made = new Texture2D[6];

        /// <summary>How many metres one tile covers.</summary>
        public static float Tile(Grain g) { return g == Grain.Wood ? 0.40f : g == Grain.Brushed ? 0.12f : g == Grain.Leather ? 0.065f : g == Grain.Cloth ? 0.05f : 0.09f; }

        public static Texture2D Of(Grain g)
        {
            if (g == Grain.None) return null;
            int k = (int)g;
            if (made[k] != null) return made[k];
            var px = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float u = x / (float)Size, v = y / (float)Size, a;
                    if (g == Grain.Leather) a = Cells(u * 22f, v * 22f, 22) * (0.93f + 0.07f * Noise(u * 5f, v * 5f, 5));
                    else if (g == Grain.Cloth)
                    {
                        // Over and under: every other thread on top.
                        float tu = u * 24f, tv = v * 24f; bool over = ((int)tu + (int)tv) % 2 == 0;
                        float across = Mathf.Abs(Mathf.Repeat(over ? tu : tv, 1f) - 0.5f) * 2f;
                        a = (over ? 1f : 0.93f) - 0.14f * across * across - 0.07f * Hash(x, y);
                    }
                    else if (g == Grain.Brushed) a = 0.86f + 0.10f * Noise(u * 3f, v * 128f, 3, 128) + 0.04f * Hash(x, y);
                    else if (g == Grain.Wood)
                    {
                        // Straight-grained: broad soft bands, fine lines along them, and shallow open pores.
                        float bend = 0.035f * Noise(u * 2f, v * 2f, 2), w = v + bend;
                        a = 0.74f + 0.13f * Noise(u * 1f, w * 14f, 1, 14) + 0.10f * Noise(u * 3f, w * 56f, 3, 56) - 0.10f * Mathf.Clamp01((Noise(u * 6f, v * 120f, 6, 120) - 0.60f) * 3f);
                    }
                    else a = 0.62f + 0.38f * Hash(x / 2, y / 2);
                    px[y * Size + x] = new Color(a, a, a, 1f);
                }
            var t = new Texture2D(Size, Size, TextureFormat.RGB24, true) { name = "grain " + g, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.DontSave };
            LookMat.AddRelief(t, px, Size, g == Grain.Leather ? 1.6f : g == Grain.Wood ? 0.6f : 0.9f);
            t.SetPixels(px); t.Apply(true, true);
            return made[k] = t;
        }

        static float Hash(int x, int y)
        {
            unchecked { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177u; return ((h ^ (h >> 16)) & 0xffff) / 65535f; }
        }

        static int Wrap(int i, int n) { return ((i % n) + n) % n; }
        static float Noise(float x, float y, int n) { return Noise(x, y, n, n); }

        /// <summary>Smooth noise that repeats after nx by ny.</summary>
        static float Noise(float x, float y, int nx, int ny)
        {
            int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(y); float fx = x - i, fy = y - j;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float a = Hash(Wrap(i, nx), Wrap(j, ny)), b = Hash(Wrap(i + 1, nx), Wrap(j, ny)), c = Hash(Wrap(i, nx), Wrap(j + 1, ny)), d = Hash(Wrap(i + 1, nx), Wrap(j + 1, ny));
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        /// <summary>Pebbled leather: light pebbles with dark creases where two of them meet.</summary>
        static float Cells(float x, float y, int n)
        {
            int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(y); float first = 9f, second = 9f;
            for (int dj = -1; dj <= 1; dj++)
                for (int di = -1; di <= 1; di++)
                {
                    int ci = Wrap(i + di, n), cj = Wrap(j + dj, n);
                    float px = i + di + 0.15f + 0.7f * Hash(ci, cj) - x, py = j + dj + 0.15f + 0.7f * Hash(ci + 57, cj + 131) - y;
                    float d = Mathf.Sqrt(px * px + py * py);
                    if (d < first) { second = first; first = d; } else if (d < second) second = d;
                }
            return Mathf.Lerp(0.66f, 1f, Mathf.Clamp01((second - first) * 3.2f));
        }
    }
}
