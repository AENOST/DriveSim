// Weather, time of day and graphics quality, put in place (Kirill, 2026-12-23). SceneLook.cs adds this. Weather and
// time come from the lesson and are put in place before it starts, never while driving (Kirill, 2026-12-24); the graphics
// quality is the learner's setting. It keeps, every frame, the learner's camera:
//   - the sun, sky, haze and ambient light of LookPresets.cs
//   - the numbers all the game's shaders share (DriveSimLook.cginc): how wet it is, the nearest street lamps, the headlights
//   - full quality: the town mirrored in the wet road (a planar reflection), and a reflection probe that moves with the
//     learner, which windows, car paint and glass reflect. A true planar mirror needs the whole town drawn once more
//     for every pane that faces another way, so only the road has one.
//   - the falling rain
// Looks only. The simulation does not know what the weather is: grip and stopping distances are those of a dry road.
using System.Collections.Generic;
using DriveSim.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriveSim.Game
{
    [DefaultExecutionOrder(500)]   // after the camera has moved
    public sealed class LookDirector : MonoBehaviour
    {
        public static bool IsEvening { get; private set; }
        /// <summary>Dipped beam and tail lights are needed: evening, rain or fog. In clear daylight running lights at the front are enough
        /// (Transportstyrelsen, "Fordonsbelysning").</summary>
        public static bool NeedsLights { get { return IsEvening || dull; } }
        static bool dull;
        static UnityFog mirrorFog; static bool closer;   // closer: there is volumetric fog, so a picture without it needs mirrorFog

        /// <summary>Unity's own fog as it is set now, to put back after a picture that needed another.
        /// Rain haze and clear days run in a straight line from start to end. Real fog takes the same share of what is left for
        /// every metre, as the volumetric fog does: in a straight line near things stayed clear, and the fog lesson was easier
        /// on the lower graphics levels than on Full (seen on Kirill's PC, 2027-01-02).</summary>
        public struct UnityFog
        {
            public FogMode Mode; public float Start, End, Density;
            public static UnityFog Now() { return new UnityFog { Mode = RenderSettings.fogMode, Start = RenderSettings.fogStartDistance, End = RenderSettings.fogEndDistance, Density = RenderSettings.fogDensity }; }
            public static UnityFog Without(LookPreset p, Weather weather)
            {
                return new UnityFog { Mode = weather == Weather.Fog ? FogMode.Exponential : FogMode.Linear, Start = p.NearHazeStart, End = p.NearHazeEnd, Density = p.FogPerMetre * 1.15f };   // the volumetric fog also glows, so it hides a little more than its thickness says
            }
            public void Put() { RenderSettings.fogMode = Mode; RenderSettings.fogStartDistance = Start; RenderSettings.fogEndDistance = End; RenderSettings.fogDensity = Density; }
        }

        /// <summary>For a camera without the volumetric fog, just before it draws: Unity's own fog, closer. The caller puts it back.</summary>
        public static void HazeForMirrors()
        {
            if (closer) mirrorFog.Put();
        }

        [System.NonSerialized] public LookPreset ClearDay;
        [System.NonSerialized] public Light Sun;
        [System.NonSerialized] public Material Sky;

        LookPreset now; GraphicsLevel level; Camera cam; LookCamera post; TownDressing town; TrackRunner runner;
        Camera mirrorCam; RenderTexture mirror; ReflectionProbe probe; int probeRun = -1; Vector3 probeAt; float probeTime = -99f, lampTime = -99f, runnerTime = -99f;
        GameObject rain; Mesh rainMesh; Material rainMat;
        const int Lamps = 16; readonly Vector4[] lamp = new Vector4[Lamps]; readonly float[] nearest = new float[Lamps + 1]; readonly int[] which = new int[Lamps + 1];
        readonly float[] mirrorCull = new float[32];
        const float RoadY = 0.03f;

        static Weather lessonWeather; static bool lessonEvening; static float lessonSight;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { lessonWeather = Weather.Clear; lessonEvening = false; lessonSight = 0f; }

        /// <summary>The weather and time of day of the lesson about to load. TrackRunner calls this before the lesson is built.
        /// sightM: in fog, how many metres away things are lost in it; 0 = the usual fog, about 140 m.</summary>
        public static void Lesson(Weather weather, bool evening, float sightM = 0f)
        {
            if (weather == lessonWeather && evening == lessonEvening && sightM == lessonSight) return;
            lessonWeather = weather; lessonEvening = evening; lessonSight = sightM;
            foreach (var d in FindObjectsByType<LookDirector>()) d.Apply();   // none yet at the very start: SceneLook applies it then
        }

        // Any setting raises Changed, the volume too: only another graphics quality is work for this.
        void OnSettings() { if (GameSettings.Graphics != level) Apply(); }

        void OnEnable() { GameSettings.Changed += OnSettings; }
        void OnDisable()
        {
            GameSettings.Changed -= OnSettings; IsEvening = dull = closer = false;
            foreach (var g in new[] { "_DSWeather", "_DSLampColour", "_DSHeadPos", "_DSMirrorOn" }) Shader.SetGlobalVector(g, Vector4.zero);
            DropMirror();
            if (rain != null) Kill(rain); if (rainMesh != null) Kill(rainMesh); if (rainMat != null) Kill(rainMat);
            if (cones != null) Kill(cones); if (coneMesh != null) Kill(coneMesh); if (coneMat != null) Kill(coneMat);
            if (probe != null) Kill(probe.gameObject); if (grass != null) Kill(grass.gameObject);
        }
        static void Kill(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        public void Apply() { Apply(lessonWeather, lessonEvening, GameSettings.Graphics, lessonSight); }

        public void Apply(Weather weather, bool evening, GraphicsLevel quality, float sightM = 0f)
        {
            now = LookPreset.Of(ClearDay, weather, evening); if (weather == Weather.Fog && sightM > 0f) now.Sight(sightM); level = quality; IsEvening = evening; dull = weather != Weather.Clear; bool full = quality == GraphicsLevel.Full;
            if (Sun != null)
            {
                Sun.transform.rotation = Quaternion.Euler(now.SunAngles); Sun.color = now.Sun; Sun.intensity = now.SunPower; Sun.shadowStrength = now.Shadow;
            }
            RenderSettings.ambientSkyColor = now.AmbientSky; RenderSettings.ambientEquatorColor = now.AmbientHorizon; RenderSettings.ambientGroundColor = now.AmbientGround;
            closer = full && now.FogPerMetre > 0f; mirrorFog = UnityFog.Without(now, weather);
            bool near = !full && now.FogPerMetre > 0f;   // no volumetric fog here: Unity's own, closer
            RenderSettings.fogColor = now.Haze;
            if (near) mirrorFog.Put(); else new UnityFog { Mode = FogMode.Linear, Start = now.HazeStart, End = now.HazeEnd, Density = 0f }.Put();
            if (Sky != null)
            {
                bool hidden = near && weather == Weather.Fog;   // then the sky is fog too
                Sky.SetColor("_Top", hidden ? Color.Lerp(now.Haze, now.SkyTop, 0.2f) : now.SkyTop); Sky.SetColor("_Middle", hidden ? now.Haze : now.SkyMiddle); Sky.SetColor("_Horizon", now.Haze);
                Sky.SetColor("_SunColour", weather == Weather.Rain || evening ? Color.black : weather == Weather.Fog ? now.Sun * 0.35f : now.Sun);   // in the evening it has set: only the glow at the horizon is left
                Sky.SetVector("_SunDir", -(Quaternion.Euler(now.SunAngles) * Vector3.forward)); Sky.SetColor("_Dusk", now.Dusk); Sky.SetFloat("_Cloud", hidden ? now.Cloud * 0.25f : now.Cloud);
                Sky.SetFloat("_Fair", evening ? now.Fair * 0.7f : now.Fair); Sky.SetFloat("_Woods", now.Fair);
            }

            // Shadows far enough to see the next block's houses shade the street, with soft edges.
            // Simple is for a phone that cannot keep up: shadows only near the car, drawn once, and no smoothing of edges.
            bool simple = quality == GraphicsLevel.Simple;
            QualitySettings.shadows = simple ? ShadowQuality.HardOnly : ShadowQuality.All;
            QualitySettings.shadowDistance = full ? 170f : simple ? 45f : 90f;
            QualitySettings.shadowCascades = full ? 4 : simple ? 1 : 2;
            QualitySettings.shadowResolution = full ? ShadowResolution.VeryHigh : simple ? ShadowResolution.Low : Application.isMobilePlatform ? ShadowResolution.Medium : ShadowResolution.High;
            // The nearest cars get most of the shadow picture: the first step ends just past the learner's own car. Unity has no virtual shadow
            // maps (that is Unreal); on a computer with memory to spare the picture is twice as fine each way instead.
            QualitySettings.shadowCascade4Split = new Vector3(0.055f, 0.15f, 0.38f); QualitySettings.shadowCascade2Split = 0.24f;
            if (Sun != null) Sun.shadowCustomResolution = full && !Application.isMobilePlatform && SystemInfo.graphicsMemorySize >= 6000 && SystemInfo.maxTextureSize >= 8192 ? 8192 : -1;
            QualitySettings.antiAliasing = full ? (Application.isMobilePlatform ? 4 : 8) : simple ? 0 : 2;   // 8 for the figures and needles of the dials
            QualitySettings.realtimeReflectionProbes = true;   // drawn when Probe() says so

            Shader.SetGlobalVector("_DSWeather", new Vector4(now.Wet, now.Rain, evening ? 1f : 0f, full ? 1f : 0f));
            Shader.SetGlobalVector("_DSRainMove", new Vector4(1.1f, -9.5f, 0.7f, 0f));
            if (!evening) { Shader.SetGlobalVector("_DSLampColour", Vector4.zero); Shader.SetGlobalVector("_DSHeadPos", Vector4.zero); }
            lampTime = probeTime = -99f;

            FindCamera();
            if (post != null) { post.Set(now, level); post.Mirror = null; }
            DropMirror();
            probeRun = -1; if (probe != null) SetProbe();
            MakeRain(); MakeCones(weather, evening);
            if (Application.isPlaying) { if (grass == null) { grass = new GameObject("Grass") { hideFlags = HideFlags.DontSave }.AddComponent<TownGrass>(); } grass.Set(quality); }
            DynamicGI.UpdateEnvironment();   // what shiny things reflect where there is no probe
        }

        TownGrass grass;   // blades round the learner

        void FindCamera()
        {
            if (cam != null) return;
            cam = Camera.main; if (cam == null) return;
            if (LookMat.Find("Post") == null) return;
            post = cam.GetComponent<LookCamera>(); if (post == null) post = cam.gameObject.AddComponent<LookCamera>();
            post.Set(now, level);
        }

        void LateUpdate() { Follow(); }

        /// <summary>Everything that depends on where the learner's camera is now.</summary>
        public void Follow()
        {
            FindCamera(); if (cam == null) return;
            if (runner == null && Time.unscaledTime > runnerTime) { runnerTime = Time.unscaledTime + 0.5f; var all = FindObjectsByType<TrackRunner>(); if (all.Length > 0) runner = all[0]; }
            if (post != null) post.Car = runner != null ? runner.EgoView : null;
            if (IsEvening) { StreetLamps(); Headlights(); }
            if (grass != null) grass.Follow(cam.transform.position);
            Probe(); if (level == GraphicsLevel.Full && now.Wet > 0f) MirrorRoad();
            if (rain != null) rain.transform.position = cam.transform.position;   // only so Unity does not think it is out of view
        }

        // ---- evening

        void StreetLamps()
        {
            if (Time.unscaledTime - lampTime < 0.1f && Application.isPlaying) return;
            lampTime = Time.unscaledTime;
            if (town == null) { var all = FindObjectsByType<TownDressing>(); if (all.Length == 0) return; town = all[0]; }
            List<Vector3> heads = town.LampHeads; int most = level == GraphicsLevel.Full ? Lamps : 6, have = 0;
            Vector3 fwd = cam.transform.forward; fwd.y = 0f; Vector3 at = cam.transform.position + fwd.normalized * (level == GraphicsLevel.Full ? 28f : 14f);
            for (int i = 0; i < heads.Count; i++)   // the nearest ones, and the first that did not make it
            {
                float dx = heads[i].x - at.x, dz = heads[i].z - at.z, d = dx * dx + dz * dz; int k = have;
                if (have == most + 1) { if (d >= nearest[most]) continue; k = most; } else have++;
                while (k > 0 && nearest[k - 1] > d) { nearest[k] = nearest[k - 1]; which[k] = which[k - 1]; k--; }
                nearest[k] = d; which[k] = i;
            }
            int n = Mathf.Min(have, most); float edge = have > most ? Mathf.Sqrt(nearest[most]) : 1e9f;
            for (int i = 0; i < Lamps; i++)
            {
                if (i >= n) { lamp[i] = Vector4.zero; continue; }
                Vector3 p = heads[which[i]]; float tall = p.y / 4.1f;   // a tall lamp is a stronger one; each fades to nothing before another lamp takes its place
                lamp[i] = new Vector4(p.x, p.y, p.z, Mathf.Clamp01((edge - Mathf.Sqrt(nearest[i])) / 12f) * tall * tall);
            }
            Cones(heads);
            Color c = LookPreset.StreetLamp;
            Shader.SetGlobalVectorArray("_DSLamp", lamp); Shader.SetGlobalVector("_DSLampColour", new Vector4(c.r, c.g, c.b, n));
        }

        // ---- the light in the air under the lamps (LampCone.shader): one mesh, one draw, as many cones as the quality allows

        const int ConesMost = 48, ConeSides = 20; const float ConeWide = 0.62f;
        GameObject cones; Mesh coneMesh; Material coneMat; readonly Vector4[] cone = new Vector4[ConesMost]; readonly float[] coneNear = new float[ConesMost + 1]; readonly int[] coneWhich = new int[ConesMost + 1];

        void MakeCones(Weather weather, bool evening)
        {
            if (cones != null) { Kill(cones); Kill(coneMesh); cones = null; }
            if (!evening || level == GraphicsLevel.Simple) return;
            Shader s = LookMat.Find("LampCone"); if (s == null) return;
            if (coneMat == null) coneMat = new Material(s) { hideFlags = HideFlags.DontSave };
            var v = new Vector3[ConesMost * ConeSides * 2]; var uv = new Vector2[v.Length]; var tri = new int[ConesMost * ConeSides * 6];
            for (int i = 0; i < ConesMost; i++) for (int k = 0; k < ConeSides; k++)
            {
                float a = k * 2f * Mathf.PI / ConeSides; int p = (i * ConeSides + k) * 2, q = (i * ConeSides + (k + 1) % ConeSides) * 2, t = (i * ConeSides + k) * 6; var side = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) / Mathf.Cos(Mathf.PI / ConeSides);
                v[p] = side * 0.02f; v[p + 1] = side + Vector3.up; uv[p] = uv[p + 1] = new Vector2(i, 0f);
                tri[t] = p; tri[t + 1] = q; tri[t + 2] = q + 1; tri[t + 3] = p; tri[t + 4] = q + 1; tri[t + 5] = p + 1;   // seen from outside
            }
            coneMesh = new Mesh { name = "lamp cones", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            coneMesh.vertices = v; coneMesh.uv = uv; coneMesh.triangles = tri; coneMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 8000f);
            cones = new GameObject("Lamp cones") { hideFlags = HideFlags.DontSave }; cones.AddComponent<MeshFilter>().sharedMesh = coneMesh;
            var r = cones.AddComponent<MeshRenderer>(); r.sharedMaterial = coneMat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            // Clear air shows little, rain and fog more. At full quality the volumetric fog lights up round the lamps by itself.
            float power = weather == Weather.Clear ? 1.0f : weather == Weather.Rain ? 2.0f : level == GraphicsLevel.Full ? 0.6f : 1.8f;
            Shader.SetGlobalVector("_DSConeLook", new Vector4(power, ConeWide, 0f, 0f)); Shader.SetGlobalVectorArray("_DSCone", new Vector4[ConesMost]);
        }

        void Cones(List<Vector3> heads)
        {
            if (cones == null) return;
            int most = level == GraphicsLevel.Full ? ConesMost : 16, have = 0; Vector3 at = cam.transform.position, fwd = cam.transform.forward; fwd.y = 0f; fwd.Normalize();
            for (int i = 0; i < heads.Count; i++)
            {
                float dx = heads[i].x - at.x, dz = heads[i].z - at.z, d = dx * dx + dz * dz; if (d > 48400f || dx * fwd.x + dz * fwd.z < -12f) continue;   // 220 m, and not behind
                int k = have; if (have == most + 1) { if (d >= coneNear[most]) continue; k = most; } else have++;
                while (k > 0 && coneNear[k - 1] > d) { coneNear[k] = coneNear[k - 1]; coneWhich[k] = coneWhich[k - 1]; k--; }
                coneNear[k] = d; coneWhich[k] = i;
            }
            int n = Mathf.Min(have, most); float edge = have > most ? Mathf.Sqrt(coneNear[most]) : 1e9f;
            for (int i = 0; i < ConesMost; i++)
            {
                if (i >= n) { cone[i] = Vector4.zero; continue; }
                Vector3 p = heads[coneWhich[i]]; cone[i] = new Vector4(p.x, p.y, p.z, Mathf.Clamp01((edge - Mathf.Sqrt(coneNear[i])) / 15f));
            }
            Shader.SetGlobalVectorArray("_DSCone", cone);
        }

        void Headlights()
        {
            Transform car = runner != null ? runner.EgoView : null;
            if (car == null || (runner.Controls != null && !runner.Controls.LightsOn)) { Shader.SetGlobalVector("_DSHeadPos", Vector4.zero); return; }
            Vector3 p = car.TransformPoint(new Vector3(0f, 0.66f, 3.55f)), d = (car.forward + Vector3.down * 0.035f).normalized;   // the front of the car, slightly down
            Shader.SetGlobalVector("_DSHeadPos", new Vector4(p.x, p.y, p.z, 0.9f)); Shader.SetGlobalVector("_DSHeadDir", d);
        }

        // ---- reflections

        /// <summary>What windows and paint reflect: the street round the learner, drawn again when they have moved on, one side of
        /// the cube a frame. Below full quality only the sky, once: without it Unity reflects a day sky in the evening.</summary>
        void Probe()
        {
            if (probe == null)
            {
                var go = new GameObject("Street reflections") { hideFlags = HideFlags.DontSave }; go.transform.SetParent(transform, false);
                probe = go.AddComponent<ReflectionProbe>();
                probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting; probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
                probe.hdr = true; probe.shadowDistance = 0f; probe.nearClipPlane = 2.6f; probe.farClipPlane = 220f;   // near: the learner's own car is not in it
                probe.clearFlags = ReflectionProbeClearFlags.Skybox; probe.size = new Vector3(20000f, 2000f, 20000f);
                SetProbe();
            }
            if (level != GraphicsLevel.Full && probeRun >= 0) return;
            Vector3 at = cam.transform.position; at.y = 3.4f;
            bool moved = (at - probeAt).sqrMagnitude > 36f, late = Time.unscaledTime - probeTime > 4f;
            if (!(moved || late) || (probeRun >= 0 && !probe.IsFinishedRendering(probeRun))) return;
            probe.transform.position = at; probeAt = at; probeTime = Time.unscaledTime;
            probeRun = probe.RenderProbe();
        }

        void SetProbe()
        {
            bool full = level == GraphicsLevel.Full; int size = full ? 128 : 32;
            if (probe.resolution != size) probe.resolution = size;
            probe.cullingMask = full ? ~0 : 0; probe.intensity = full ? 1f : 0.55f;   // only sky in it: the houses would hide about half
        }

        /// <summary>The town as the road mirrors it: the learner's camera turned upside down under the road.</summary>
        void MirrorRoad()
        {
            if (post == null || !post.enabled) return;
            Vector3 eye = cam.transform.position; if (eye.y < RoadY + 0.05f) return;
            if (mirrorCam == null)
            {
                var go = new GameObject("Road mirror") { hideFlags = HideFlags.DontSave }; go.transform.SetParent(transform, false);
                mirrorCam = go.AddComponent<Camera>(); mirrorCam.enabled = false;
            }
            int w = Mathf.Clamp(cam.pixelWidth / 2, 64, 1280), h = Mathf.Clamp(cam.pixelHeight / 2, 36, 720);
            if (mirror == null || mirror.width != w || mirror.height != h)
            {
                DropMirror();
                mirror = new RenderTexture(w, h, 16, SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf) ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.Default)
                { name = "Road mirror", useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            }
            mirrorCam.CopyFrom(cam); mirrorCam.enabled = false; mirrorCam.targetTexture = mirror; mirrorCam.depthTextureMode = DepthTextureMode.None;
            mirrorCam.allowMSAA = false; mirrorCam.useOcclusionCulling = false; mirrorCam.renderingPath = RenderingPath.Forward;
            mirrorCam.transform.SetPositionAndRotation(new Vector3(eye.x, 2f * RoadY - eye.y, eye.z), cam.transform.rotation);
            var flip = Matrix4x4.identity; flip.m11 = -1f; flip.m13 = 2f * RoadY;   // y becomes 2 * RoadY - y
            mirrorCam.worldToCameraMatrix = cam.worldToCameraMatrix * flip;
            // Nothing under the road: the near plane is laid along it.
            Matrix4x4 view = mirrorCam.worldToCameraMatrix; Vector3 n = view.MultiplyVector(Vector3.up).normalized, on = view.MultiplyPoint(new Vector3(0f, RoadY + 0.01f, 0f));
            mirrorCam.projectionMatrix = cam.CalculateObliqueMatrix(new Vector4(n.x, n.y, n.z, -Vector3.Dot(on, n)));
            // The volumetric fog is not in this picture, so Unity's own comes closer; what it hides need not be drawn.
            var haze = UnityFog.Now(); bool foggy = now.FogPerMetre > 0f;
            if (foggy)
            {
                HazeForMirrors();
                float lost = mirrorFog.Mode == FogMode.Linear ? now.NearHazeEnd : 4f / mirrorFog.Density;   // 2 % of it is left there
                for (int i = 0; i < mirrorCull.Length; i++) mirrorCull[i] = lost;
                mirrorCam.layerCullDistances = mirrorCull; mirrorCam.layerCullSpherical = true;   // measured from the eye: the slanted far plane would drop near houses
            }
            float shadows = QualitySettings.shadowDistance; bool back = GL.invertCulling;
            QualitySettings.shadowDistance = 0f; GL.invertCulling = !back;
            Shader.SetGlobalVector("_DSMirrorOn", Vector4.zero);
            try { mirrorCam.Render(); } finally { GL.invertCulling = back; QualitySettings.shadowDistance = shadows; haze.Put(); }
            post.Mirror = mirror;
        }

        void DropMirror()
        {
            if (post != null) post.Mirror = null;
            if (mirrorCam != null) mirrorCam.targetTexture = null;
            if (mirror != null) { mirror.Release(); Kill(mirror); mirror = null; }
        }

        // ---- rain

        void MakeRain()
        {
            if (rain != null) { Kill(rain); Kill(rainMesh); rain = null; }
            if (now.Rain <= 0f) return;
            Shader s = LookMat.Find("Rain"); if (s == null) return;
            if (rainMat == null) rainMat = new Material(s) { hideFlags = HideFlags.DontSave };
            int n = level == GraphicsLevel.Full ? 6000 : level == GraphicsLevel.Medium ? 2500 : 1200; var rnd = new System.Random(77);
            var v = new Vector3[n * 4]; var uv = new Vector2[n * 4]; var tri = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                var p = new Vector3((float)rnd.NextDouble(), (float)rnd.NextDouble(), (float)rnd.NextDouble()); int a = i * 4, t = i * 6;
                for (int k = 0; k < 4; k++) { v[a + k] = p; uv[a + k] = new Vector2(k == 0 || k == 1 ? -1f : 1f, k == 1 || k == 2 ? 1f : 0f); }
                tri[t] = a; tri[t + 1] = a + 1; tri[t + 2] = a + 2; tri[t + 3] = a; tri[t + 4] = a + 2; tri[t + 5] = a + 3;
            }
            rainMesh = new Mesh { name = "rain", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            rainMesh.vertices = v; rainMesh.uv = uv; rainMesh.triangles = tri; rainMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 60f);
            rain = new GameObject("Rain") { hideFlags = HideFlags.DontSave };
            rain.AddComponent<MeshFilter>().sharedMesh = rainMesh;
            var r = rain.AddComponent<MeshRenderer>(); r.sharedMaterial = rainMat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
    }
}
