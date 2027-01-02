// The day the lesson is driven in (Kirill, 2026-12-13: "designa allt fint, realistiskt"): a late-morning sun with
// soft shadows, a sky with a sun disc in it, daylight from above and bounced up from the ground, a haze that fades
// the far side of town the way air does, and grass that is not one flat colour. Set from code at start, so the
// scene needs no assets and works on the built-in pipeline the project uses today and on URP.
//
// The colours and numbers that make the look are in the LOOK block below, for the Visual lane to tune.
using UnityEngine;
using UnityEngine.Rendering;

namespace DriveSim.Game
{
    public sealed class SceneLook : MonoBehaviour
    {
        [Tooltip("The sun. Empty = the first directional light in the scene.")]
        public Light Sun;
        [Tooltip("The grass plane. Empty = the object called Ground.")]
        public Renderer Ground;
        [Tooltip("Metres a grass texture tile covers.")]
        public float GrassTileM = 13f;
        Mesh groundVisual; Material skyMat;

        // ---- LOOK: the Visual lane (Gemini) may change anything between here and END LOOK. Rules: docs/agents/figures.md
        static readonly Vector3 SunAngles = new Vector3(47f, -36f, 0f);   // elevation, compass: mid-morning in May
        static readonly Color SunColour = new Color(1.0f, 0.97f, 0.92f);
        const float SunIntensity = 0.91f, ShadowStrength = 0.55f;
        static readonly Color AmbientSky = new Color(0.66f, 0.72f, 0.80f), AmbientHorizon = new Color(0.63f, 0.64f, 0.63f), AmbientGround = new Color(0.37f, 0.38f, 0.32f);
        static readonly Color Haze = new Color(0.72f, 0.81f, 0.89f);
        const float HazeStartM = 165f, HazeEndM = 1250f;
        static readonly Color SkyTint = new Color(0.53f, 0.63f, 0.75f), SkyGround = new Color(0.42f, 0.45f, 0.43f);
        static readonly Color SkyTop = new Color(0.34f, 0.53f, 0.80f), SkyMiddle = new Color(0.55f, 0.71f, 0.88f);   // down to Haze at the horizon
        const float SkyExposure = 1.04f, Atmosphere = 1.02f, SunSize = 0.035f;
        static readonly Color GrassA = new Color(0.21f, 0.31f, 0.11f), GrassB = new Color(0.27f, 0.38f, 0.14f), GrassDry = new Color(0.38f, 0.39f, 0.20f);
        // ---- END LOOK

        void Awake()
        {
            if (Sun == null) foreach (var l in UnityEngine.Object.FindObjectsByType<Light>()) if (l.type == LightType.Directional) { Sun = l; break; }
            if (Sun != null)
            {
                Sun.transform.rotation = Quaternion.Euler(SunAngles);
                Sun.color = SunColour; Sun.intensity = SunIntensity;
                Sun.shadows = LightShadows.Soft; Sun.shadowStrength = ShadowStrength;
                Sun.shadowBias = 0.04f; Sun.shadowNormalBias = 0.3f;
                RenderSettings.sun = Sun;
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = AmbientSky; RenderSettings.ambientEquatorColor = AmbientHorizon; RenderSettings.ambientGroundColor = AmbientGround;

            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Haze; RenderSettings.fogStartDistance = HazeStartM; RenderSettings.fogEndDistance = HazeEndM;

            // Our own sky: blue down to the colour of the haze, so far houses fade into it. Unity's procedural sky turned
            // yellow-green at the horizon in this project's gamma colours; it stays as the way out if ours is missing.
            Shader own = Resources.Load<Shader>("DriveSim/Sky"), sky = own != null && own.isSupported ? null : Shader.Find("Skybox/Procedural");
            if (own != null && own.isSupported)
            {
                var m = new Material(own);
                m.SetColor("_Top", SkyTop); m.SetColor("_Middle", SkyMiddle); m.SetColor("_Horizon", Haze); m.SetColor("_SunColour", SunColour);
                m.SetVector("_SunDir", -(Quaternion.Euler(SunAngles) * Vector3.forward));
                RenderSettings.skybox = skyMat = m;
            }
            if (sky != null)
            {
                var m = new Material(sky);
                if (m.HasProperty("_SunDisk")) m.SetFloat("_SunDisk", 2f);   // high quality disc
                if (m.HasProperty("_SunSize")) m.SetFloat("_SunSize", SunSize);
                if (m.HasProperty("_AtmosphereThickness")) m.SetFloat("_AtmosphereThickness", Atmosphere);
                if (m.HasProperty("_SkyTint")) m.SetColor("_SkyTint", SkyTint);
                if (m.HasProperty("_GroundColor")) m.SetColor("_GroundColor", SkyGround);
                if (m.HasProperty("_Exposure")) m.SetFloat("_Exposure", SkyExposure);
                RenderSettings.skybox = m;
            }

            QualitySettings.shadowProjection = ShadowProjection.StableFit;   // how far and how fine: LookDirector
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;

            var cam = Camera.main;
            if (cam != null) { cam.farClipPlane = Mathf.Max(cam.farClipPlane, HazeEndM + 300f); cam.allowHDR = true; cam.allowMSAA = true; cam.clearFlags = CameraClearFlags.Skybox; }

            if (Ground == null) { var g = GameObject.Find("Ground"); if (g != null) Ground = g.GetComponent<Renderer>(); }
            if (Ground != null && Ground.sharedMaterial != null)
            {
                // Road strips and the original ground plane are both at y=0. Lower only the visual mesh
                // to avoid grass/asphalt z-fighting; the MeshCollider and simulation remain at road level.
                var filter = Ground.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null && filter.sharedMesh.isReadable)
                {
                    groundVisual = Instantiate(filter.sharedMesh);
                    groundVisual.name = "DriveSim grass below road"; groundVisual.hideFlags = HideFlags.DontSave;
                    var verts = groundVisual.vertices;
                    float drop = 0.045f / Mathf.Max(0.001f, Mathf.Abs(Ground.transform.lossyScale.y));
                    for (int i = 0; i < verts.Length; i++) verts[i].y -= drop;
                    groundVisual.vertices = verts; groundVisual.RecalculateBounds();
                    filter.sharedMesh = groundVisual;
                }
                var gm = new Material(Ground.sharedMaterial) { color = Color.white };
                if (LookMat.Surface != null) gm = new Material(LookMat.Surface);
                var photo = LookMat.Surface != null ? LookMat.Ground("grass") : null; float tileM = photo != null ? 5f : GrassTileM;   // blades the size of blades
                gm.mainTexture = photo != null ? photo : Grass(256);
                // A Plane is 10 m across at scale 1: tile so one texture covers about that many metres.
                float metres = 10f * Mathf.Max(Ground.transform.localScale.x, Ground.transform.localScale.z);
                VisualLook.Matte(gm);
                gm.mainTextureScale = new Vector2(metres / tileM, metres / tileM);
                LookMat.Detail(gm, photo != null ? 0.8f : 0f, photo != null ? 0.6f : 1.2f, photo != null ? 350f : 900f, 0f, true, false);
                if (gm.HasProperty("_Meadow")) gm.SetFloat("_Meadow", 1f);
                Ground.sharedMaterial = gm;
            }
            // Weather, evening, reflections and the finished picture start from this clear day.
            var director = GetComponent<LookDirector>(); if (director == null) director = gameObject.AddComponent<LookDirector>();
            director.Sun = Sun; director.Sky = skyMat; director.ClearDay = new LookPreset
            {
                SunAngles = SunAngles, Sun = SunColour, SunPower = SunIntensity, Shadow = ShadowStrength,
                AmbientSky = AmbientSky, AmbientHorizon = AmbientHorizon, AmbientGround = AmbientGround,
                Haze = Haze, HazeStart = HazeStartM, HazeEnd = HazeEndM, SkyTop = SkyTop, SkyMiddle = SkyMiddle,
            };
            director.Apply();
        }

        void OnDestroy() { if (groundVisual != null) Destroy(groundVisual); }

        /// <summary>Grass seen from a car: two greens in soft patches, a few dry spots, fine speckle. Tileable.</summary>
        static Texture2D Grass(int s)
        {
            var t = new Texture2D(s, s, TextureFormat.RGB24, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8, hideFlags = HideFlags.DontSave };
            var px = new Color[s * s];
            var rng = new System.Random(1213);
            float[] fine = new float[s * s];
            for (int i = 0; i < fine.Length; i++) fine[i] = (float)rng.NextDouble();
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float u = x / (float)s, v = y / (float)s;
                    // Periodic noise (sums of sines with whole periods), so the tile edges meet.
                    float patch = 0.5f + 0.25f * Mathf.Sin(2 * Mathf.PI * (u * 2 + 0.3f * Mathf.Sin(2 * Mathf.PI * v))) * Mathf.Sin(2 * Mathf.PI * (v * 3 + 0.2f))
                                       + 0.15f * Mathf.Sin(2 * Mathf.PI * (u * 5 + v * 4)) + 0.1f * Mathf.Sin(2 * Mathf.PI * (v * 7 - u * 2));
                    float dry = Mathf.Clamp01((Mathf.Sin(2 * Mathf.PI * (u * 3 + v)) * Mathf.Sin(2 * Mathf.PI * (v * 2 - u)) - 0.55f) * 3f);
                    Color c = Color.Lerp(GrassA, GrassB, Mathf.Clamp01(patch));
                    c = Color.Lerp(c, GrassDry, dry * 0.6f);
                    float speck = (fine[y * s + x] - 0.5f) * 0.085f;
                    speck += 0.018f * Mathf.Sin(2 * Mathf.PI * (u * 19 + v * 13));
                    px[y * s + x] = new Color(Mathf.Clamp01(c.r + speck), Mathf.Clamp01(c.g + speck * 1.2f), Mathf.Clamp01(c.b + speck * 0.6f));
                }
            t.SetPixels(px); t.Apply(true, true);
            return t;
        }
    }
}
