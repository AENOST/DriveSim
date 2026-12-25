// What you see from the driver's seat (Kirill, 2026-12-13): dashboard, a steering wheel that turns with the
// steering, a dial whose needle shows the speed, A-pillars, roof lining, door tops, mirror, and the bonnet in the
// car's own paint. Built in code (ShapeSink), no assets, like the rest of the car. This file is what moves and when; the
// cabin itself is in DriverCockpit.Cabin.cs, the dials and warning lamps in DriverCockpit.Gauges.cs, the map on the centre
// screen in DriverCockpit.Screen.cs, and the people, who are also seen from outside, in DriverCockpit.People.cs.
//
// While it shows, the car's outside body still casts its shadow but is not drawn: from inside, its panels would
// only get in the way. Visual only - the wheel and needle read the simulation, nothing here feeds it.
//
// Positions are in the cabin's frame: +z forward, -x left (Swedish cars are left-hand drive), y up from the road, and the
// rear axle CabinZ behind the origin. The driver's eyes are Eye.
using System.Collections.Generic;
using DriveSim.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriveSim.Game
{
    public sealed partial class DriverCockpit : MonoBehaviour
    {
        public TrackRunner Runner;
        [Tooltip("Steering wheel turns per road-wheel turn. Around 15 in a small car.")]
        public float SteeringRatio = 15f;
        [Tooltip("The dial's scale, as the on-screen speedometer's.")]
        public float MaxKmh = 140f;   // the same scale as the on-screen speedometer

        // ---- LOOK: the Visual lane (Gemini) may change anything between here and END LOOK. Rules: docs/agents/figures.md
        static readonly Color SoftTop = new Color(0.17f, 0.175f, 0.185f), Panel = new Color(0.22f, 0.225f, 0.235f), Dark = new Color(0.06f, 0.063f, 0.07f);
        static readonly Color Lining = new Color(0.88f, 0.86f, 0.83f), Seat = new Color(0.66f, 0.50f, 0.36f), SeatSide = new Color(0.56f, 0.42f, 0.30f);
        static readonly Color Leather = new Color(0.14f, 0.142f, 0.15f), Stitch = new Color(0.80f, 0.66f, 0.50f), Carpet = new Color(0.16f, 0.155f, 0.15f);
        static readonly Color GlossBlack = new Color(0.02f, 0.022f, 0.028f), Satin = new Color(0.72f, 0.74f, 0.76f), Driftwood = new Color(0.52f, 0.46f, 0.40f), Grille = new Color(0.30f, 0.31f, 0.33f);
        static readonly Color NeedleCol = new Color(1f, 0.36f, 0.20f), Print = new Color(0.90f, 0.93f, 0.96f), PrintDim = new Color(0.42f, 0.47f, 0.53f);
        static readonly Color Tile = new Color(0.10f, 0.16f, 0.23f), TileInk = new Color(0.45f, 0.72f, 0.95f), Glow = new Color(0.98f, 0.80f, 0.56f);
        static readonly Color LampGreen = new Color(0.15f, 0.90f, 0.35f), LampOff = new Color(0.07f, 0.12f, 0.09f), BrakeArc = new Color(0.95f, 0.55f, 0.15f);
        // ---- END LOOK

        /// <summary>How far ahead of the rear axle the cabin's origin is: that puts its wheel, seats and windows where the learner's
        /// own car (car-sedan-a) has them.</summary>
        public const float CabinZ = 0.15f;
        static readonly Vector3 Eye = new Vector3(-0.37f, 1.155f, 1.08f);
        /// <summary>The driver's eyes in the car's frame.</summary>
        public static Vector3 EyeInCar { get { return Eye + new Vector3(0f, 0f, CabinZ); } }

        Transform root, crew, wheelSpin, stalk;
        readonly SoftWheel softWheel = new SoftWheel();
        Color paint = VisualLook.LearnerPaint;
        readonly Dictionary<Renderer, ShadowCastingMode> hidden = new Dictionary<Renderer, ShadowCastingMode>();
        bool shown;

        /// <summary>The cabin is made and drawn for the driver's view only; whoever sits in the car is always there.</summary>
        public void Show(bool on)
        {
            if (crew == null) { crew = Child("crew", transform, new Vector3(0f, 0f, CabinZ), Quaternion.identity); Board(); }
            if (on && root == null) Build();
            if (root != null) root.gameObject.SetActive(on);
            if (driver != null) { driver.gameObject.SetActive(!on); Wear(learnerBelt, !on); }   // from their own eyes: only the arms and legs of the cabin
            if (on == shown) return;
            shown = on; softWheel.Reset(); ShowsSpeed = on; ShowsMap = on && map != null; mapWide = 0f;
            if (on)
            {
                hidden.Clear();
                foreach (var r in GetComponentsInChildren<Renderer>(true))
                {
                    if (r.transform.IsChildOf(root) || r.transform.IsChildOf(crew)) continue;
                    hidden[r] = r.shadowCastingMode;
                    r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;   // its shadow stays on the road
                }
            }
            else
            {
                foreach (var kv in hidden) if (kv.Key != null) kv.Key.shadowCastingMode = kv.Value;
                hidden.Clear();
            }
        }

        void Update()
        {
            if (crew == null || Runner == null) return;
            if (Runner.Sim == null) { if (shown) Sleep(); return; }   // between two lessons
            var ego = Runner.Sim.Ego;
            // Sim: positive steer is to the left. Seen from the seat, a left turn of the wheel is counter-clockwise.
            // Eased: the simulation turns the road wheels faster than any arms could turn this.
            float wheel = softWheel.Step((float)(ego.SteerAngle * Mathf.Rad2Deg) * SteeringRatio, Time.deltaTime);
            InstructorSteers = Runner.Sim.Steering;
            Ride(wheel);
            if (!shown) return;
            // Said again every picture: a car that is taken away in the same moment says no as it goes, and then the flat
            // speedometer and map would come back on top of this car's own.
            ShowsSpeed = true; ShowsMap = map != null;
            if (wheelSpin != null) wheelSpin.localRotation = Quaternion.Euler(0f, 0f, wheel);
            Indicator ind = Runner.Controls != null ? Runner.Controls.Indicator : Indicator.Off;
            if (stalk != null) stalk.localRotation = Quaternion.Euler(0f, 0f, ind == Indicator.Left ? 9f : ind == Indicator.Right ? -9f : 0f);
            bool reverse = Runner.Controls != null && Runner.Controls.Reverse;
            Gauges(ind, reverse); ScreenMap(reverse); MoveArms(wheel, ind, reverse);
            if (reversing != null && reversing.Glass.activeSelf != reverse) reversing.Glass.SetActive(reverse);
        }

        void OnDestroy()
        {
            if (shown) ShowsSpeed = ShowsMap = false;
            if (mapMaterial != null) Destroy(mapMaterial);
            if (mirrors != null) { foreach (var m in mirrors) m.Release(); reversing.Release(); }
            foreach (var part in new[] { root, crew })
                if (part != null) foreach (var mf in part.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.sharedMesh != null && mf.GetComponentInParent<PedestrianFigure>(true) == null && (digitMesh == null || System.Array.IndexOf(digitMesh, mf.sharedMesh) < 0)) Destroy(mf.sharedMesh);
        }

        // ---- building it. +z forward, so what faces the driver faces -z.

        void Build()
        {
            var body = GetComponentInChildren<CarBody>();
            if (body != null) paint = body.ShownPaint;
            root = Child("Cockpit", transform, new Vector3(0f, 0f, CabinZ), Quaternion.identity);
            var s = new ShapeSink();
            Dashboard(s); Centre(s); Doors(s); Roof(s); Seats(s); Outside(s);
            Cluster(s);
            s.Flush(root);
            Steering();
            Mirrors();
            MapScreen();
            OwnBody();
        }

        static Transform Child(string name, Transform parent, Vector3 pos, Quaternion rot)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false); t.localPosition = pos; t.localRotation = rot;
            return t;
        }

        static readonly Dictionary<long, Material> mats = new Dictionary<long, Material>();

        static Material Mat(Color c, bool unlit, float gloss = 0.25f, Grain grain = Grain.None)
        {
            long key = ((long)grain << 40) | ((long)Mathf.RoundToInt(gloss * 100) << 32) | ((long)Mathf.RoundToInt(c.r * 255) << 24) | ((long)Mathf.RoundToInt(c.g * 255) << 16) | ((long)Mathf.RoundToInt(c.b * 255) << 8) | (unlit ? 1L : 0L);
            Material m;
            if (mats.TryGetValue(key, out m) && m != null) return m;
            bool srp = GraphicsSettings.currentRenderPipeline != null;
            Shader s = Shader.Find(unlit ? (srp ? "Universal Render Pipeline/Unlit" : "Unlit/Color") : (srp ? "Universal Render Pipeline/Lit" : "Standard"));
            if (!unlit && LookMat.Surface != null) s = LookMat.Surface;
            m = new Material(s) { color = c };
            if (!unlit) VisualLook.Matte(m, gloss);
            if (grain != Grain.None) { m.mainTexture = CockpitGrain.Of(grain); float k = 1f / CockpitGrain.Tile(grain); m.mainTextureScale = new Vector2(k, k); if (!unlit) LookMat.Detail(m, grain == Grain.Leather || grain == Grain.Cloth ? 0.5f : 1f, 0.12f, 60f); }
            mats[key] = m;
            return m;
        }
    }
}
