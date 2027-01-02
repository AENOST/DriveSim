// The materials the look is made of (Kirill, 2026-12-23): surfaces with a normal map, a roughness map and procedural
// grain, lamps that shine, and paint. The shaders are in Resources/DriveSim/Look. Each method gives null, or leaves the
// material alone, where a shader is missing or the graphics card cannot run it; the caller then does as before.
using System.Collections.Generic;
using UnityEngine;

namespace DriveSim.Game
{
    public static class LookMat
    {
        static readonly Dictionary<string, Shader> found = new Dictionary<string, Shader>();
        static readonly Dictionary<Texture, Texture2D> reliefs = new Dictionary<Texture, Texture2D>();

        /// <summary>One of the shaders in Resources/DriveSim/Look, or null.</summary>
        public static Shader Find(string name)
        {
            Shader s;
            if (found.TryGetValue(name, out s) && s != null) return s;
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null) return null;   // written for the built-in pipeline
            s = Resources.Load<Shader>("DriveSim/Look/" + name);
            if (s == null || !s.isSupported) { if (!found.ContainsKey(name)) Debug.LogWarning("LookMat: the shader " + name + " is missing or unsupported here; drawn plainly instead."); s = null; }
            return found[name] = s;
        }

        public static Shader Surface { get { return Find("Surface"); } }

        /// <summary>Paint: signs, road paint, plates. The same in sun and shade; in the evening it needs a lamp to be seen.</summary>
        public static Material Paint(string name, bool lines = false)
        {
            Shader s = Find("Glow"); if (s == null) return null;
            var m = new Material(s) { name = name, hideFlags = HideFlags.DontSave };
            if (lines) { m.SetFloat("_Line", 1f); m.SetFloat("_Cull", 0f); m.SetFloat("_ZWrite", 0f); m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent; }
            return m;
        }

        /// <summary>Words painted on a sign, in this font. Unlike the font's own material it is hidden by what stands in front.</summary>
        public static Material Words(Font font)
        {
            Shader s = Find("SignText"); if (s == null) return null;
            var m = new Material(s) { name = "Sign words", hideFlags = HideFlags.DontSave, mainTexture = font.material.mainTexture };
            Font.textureRebuilt += f => { if (f == font && m != null) m.mainTexture = f.material.mainTexture; };   // when the font needs more letters
            return m;
        }

        /// <summary>A lamp glass. power: how much brighter than its colour. scatter: 0 = a clear lens, 1 = a milky globe.
        /// eveningOnly: lit when it is evening (a street lamp), else always (a brake lamp, shown only while it is on).</summary>
        public static Material Lamp(Color c, float power, float scatter, bool eveningOnly)
        {
            Shader s = Find("Glow"); if (s == null) return null;
            var m = new Material(s) { name = "Lamp", hideFlags = HideFlags.DontSave, color = c };
            m.SetFloat("_Power", power); m.SetFloat("_Scatter", scatter); m.SetFloat("_Evening", eveningOnly ? 1f : 0f);
            return m;
        }

        /// <summary>The look of a car's or a person's outside (Body.shader), or null: then the caller uses Standard as before.
        /// relief: how deep the folds and seams of the picture are, metres from black to white.</summary>
        public static Material Body(string name, Color c, Texture picture, float gloss, float metal, float relief, float weave, float flake, float dust, bool outside)
        {
            Shader s = Find("Body"); if (s == null) return null;
            var m = new Material(s) { name = name, hideFlags = HideFlags.DontSave, color = c, mainTexture = picture };
            m.SetFloat("_Glossiness", gloss); m.SetFloat("_Metallic", metal); m.SetFloat("_Bump", picture != null ? relief : 0f);
            m.SetFloat("_Weave", weave); m.SetFloat("_Flake", flake); m.SetFloat("_Dust", dust); m.SetFloat("_Outside", outside ? 1f : 0f);
            return m;
        }

        /// <summary>A photographed ground (scripts/unity/ground_textures.py) with its relief, or null if it is not there.</summary>
        public static Texture2D Ground(string name)
        {
            var t = Resources.Load<Texture2D>("DriveSim/CC0/Ground/" + name); if (t == null) return null;
            var r = Resources.Load<Texture2D>("DriveSim/CC0/Ground/" + name + "_relief"); if (r != null) reliefs[t] = r;
            return t;
        }

        /// <summary>Gives a Surface material its relief and grain. Does nothing to any other material.</summary>
        public static void Detail(Material m, float relief, float grain, float grainsPerTile, float stones = 0f, bool wettable = false, bool puddles = false)
        {
            if (m == null || Surface == null || m.shader != Surface) return;
            Texture2D r = null;
            if (m.mainTexture != null) reliefs.TryGetValue(m.mainTexture, out r);
            if (r != null) m.SetTexture("_Relief", r);
            m.SetFloat("_ReliefScale", r != null ? relief : 0f);
            m.SetFloat("_Plain", m.mainTexture == null ? 1f : 0f);
            m.SetFloat("_Grain", grain); m.SetFloat("_GrainPerTile", grainsPerTile); m.SetFloat("_Stones", stones);
            m.SetFloat("_Wettable", wettable ? 1f : 0f); m.SetFloat("_Puddles", puddles ? 1f : 0f);
        }

        /// <summary>Works out a picture's normal map (rg how it slopes, b how deep in a crease) and roughness map (a) from the
        /// picture itself: dark lines are grooves, and a groove is rough. For pictures that tile.</summary>
        public static void AddRelief(Texture2D picture, Color[] px, int size, float strength)
        {
            if (Surface == null) return;
            var outp = new Color32[size * size]; float mean = 0f;
            for (int i = 0; i < px.Length; i++) mean += px[i].r;
            mean /= px.Length;
            for (int y = 0; y < size; y++)
            {
                int up = (y + 1) % size * size, down = (y + size - 1) % size * size, row = y * size;
                for (int x = 0; x < size; x++)
                {
                    int r = (x + 1) % size, l = (x + size - 1) % size; float h = px[row + x].r;
                    float dx = Mathf.Clamp((px[row + r].r - px[row + l].r) * strength, -1f, 1f), dy = Mathf.Clamp((px[up + x].r - px[down + x].r) * strength, -1f, 1f);
                    float around = (px[row + r].r + px[row + l].r + px[up + x].r + px[down + x].r) * 0.25f;
                    float crease = Mathf.Clamp01(1f - Mathf.Max(0f, Mathf.Max(around, mean) - h) * 2.2f), rough = Mathf.Clamp01(0.5f + (mean - h) * 1.6f);
                    outp[row + x] = new Color(dx * 0.5f + 0.5f, dy * 0.5f + 0.5f, crease, rough);
                }
            }
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, true) { name = picture.name + " relief", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.DontSave };
            t.SetPixels32(outp); t.Apply(true, true);
            reliefs[picture] = t;
        }
    }
}
