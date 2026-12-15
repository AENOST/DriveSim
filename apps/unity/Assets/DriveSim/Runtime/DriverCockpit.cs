// What you see from the driver's seat (Kirill, 2026-12-13): dashboard, a steering wheel that turns with the
// steering, a dial whose needle shows the speed, A-pillars, roof lining, door tops, mirror, and the bonnet in the
// car's own paint. Built from primitives in code, no assets, like the rest of the car.
//
// While it shows, the car's outside body still casts its shadow but is not drawn: from inside, its panels would
// only get in the way. Visual only - the wheel and needle read the simulation, nothing here feeds it.
//
// Positions are in the car's frame: rear axle at the origin, +z forward, -x left (Swedish cars are left-hand
// drive), y up from the road. The driver's eyes are ChaseCamera.EyeLocal (-0.37, 1.17, 1.15).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriveSim.Game
{
    public sealed class DriverCockpit : MonoBehaviour
    {
        public TrackRunner Runner;
        [Tooltip("Steering wheel turns per road-wheel turn. Around 15 in a small car.")]
        public float SteeringRatio = 15f;
        [Tooltip("The dial's scale, as the on-screen speedometer's.")]
        public float MaxKmh = 140f;   // the same scale as the on-screen speedometer

        // ---- LOOK: the Visual lane (Gemini) may change anything between here and END LOOK. Rules: docs/agents/figures.md
        static readonly Color Dash = new Color(0.10f, 0.15f, 0.22f), DashTop = new Color(0.055f, 0.08f, 0.12f);
        static readonly Color Lining = new Color(0.66f, 0.70f, 0.75f), Door = new Color(0.17f, 0.22f, 0.29f);
        static readonly Color Pillar = new Color(0.13f, 0.17f, 0.23f), WheelRim = VisualLook.Graphite;
        static readonly Color DialFace = new Color(0.035f, 0.055f, 0.09f), NeedleCol = GameUI.Accent, MirrorGlass = new Color(0.40f, 0.50f, 0.62f);
        static readonly Color Satin = VisualLook.Alloy;
        // ---- END LOOK

        Transform root, wheelSpin, needlePivot;
        Color paint = VisualLook.LearnerPaint;
        readonly Dictionary<Renderer, ShadowCastingMode> hidden = new Dictionary<Renderer, ShadowCastingMode>();
        bool shown;

        public void Show(bool on)
        {
            if (on && root == null) Build();
            if (root != null) root.gameObject.SetActive(on);
            if (on == shown) return;
            shown = on;
            if (on)
            {
                hidden.Clear();
                foreach (var r in GetComponentsInChildren<Renderer>(true))
                {
                    if (root != null && r.transform.IsChildOf(root)) continue;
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
            if (!shown || Runner == null || Runner.Sim == null) return;
            var ego = Runner.Sim.Ego;
            // Sim: positive steer is to the left. Seen from the seat, a left turn of the wheel is counter-clockwise.
            if (wheelSpin != null) wheelSpin.localRotation = Quaternion.Euler(0f, 0f, (float)(ego.SteerAngle * Mathf.Rad2Deg) * SteeringRatio);
            if (needlePivot != null)
            {
                float kmh = Mathf.Abs((float)ego.Speed) * 3.6f;
                needlePivot.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Lerp(-135f, 135f, Mathf.Clamp01(kmh / MaxKmh)));
            }
        }

        void Build()
        {
            var body = GetComponentInChildren<CarBody>();
            if (body != null) paint = body.Paint;
            root = new GameObject("Cockpit").transform;
            root.SetParent(transform, false);

            // Dashboard, and the dark top of it that the windscreen meets.
            Box("dash", new Vector3(0f, 0.85f, 2.07f), new Vector3(1.64f, 0.17f, 0.52f), Dash);
            Box("dash top", new Vector3(0f, 0.945f, 2.12f), new Vector3(1.64f, 0.025f, 0.42f), DashTop);
            Box("satin dash inlay", new Vector3(0f, 0.875f, 1.803f), new Vector3(1.55f, 0.018f, 0.015f), Satin);
            for (int i = 0; i < 3; i++) Box("air vent", new Vector3(0.43f, 0.83f + i * 0.026f, 1.801f), new Vector3(0.34f, 0.012f, 0.02f), DashTop);
            // Centre console and the screen on it.
            Box("console", new Vector3(0f, 0.62f, 1.62f), new Vector3(0.26f, 0.42f, 0.55f), Dash);
            Box("screen", new Vector3(0f, 0.88f, 1.795f), new Vector3(0.24f, 0.13f, 0.015f), DialFace, Quaternion.Euler(-12f, 0f, 0f));

            // Instrument cluster in front of the driver: a hood, a dial, a needle.
            Box("binnacle", new Vector3(-0.37f, 1.045f, 1.9f), new Vector3(0.42f, 0.06f, 0.22f), DashTop);
            var dial = new GameObject("dial").transform;
            dial.SetParent(root, false);
            dial.localPosition = new Vector3(-0.37f, 0.94f, 1.79f);   // just proud of the dash front (z 1.81)
            dial.localRotation = Quaternion.Euler(-14f, 0f, 0f);   // tipped back towards the driver's eyes
            var face = Part(PrimitiveType.Cylinder, dial, Vector3.zero, new Vector3(0.12f, 0.002f, 0.12f), DialFace, false);
            face.localRotation = Quaternion.Euler(90f, 0f, 0f);
            needlePivot = new GameObject("needle").transform;
            needlePivot.SetParent(dial, false);
            needlePivot.localPosition = new Vector3(0f, 0f, -0.004f);
            Part(PrimitiveType.Cube, needlePivot, new Vector3(0f, 0.025f, 0f), new Vector3(0.005f, 0.05f, 0.003f), NeedleCol, true);
            for (int k = 0; k <= 8; k++)   // a mark every 10 km/h
            {
                var m = new GameObject("mark").transform;
                m.SetParent(dial, false);
                m.localPosition = new Vector3(0f, 0f, -0.002f);
                m.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Lerp(-135f, 135f, k / 8f));
                Part(PrimitiveType.Cube, m, new Vector3(0f, 0.052f, 0f), new Vector3(0.004f, 0.011f, 0.002f), Color.white, true);
            }

            // Steering wheel on a column, its plane tipped back about 22 degrees from upright.
            var column = new GameObject("steering").transform;
            column.SetParent(root, false);
            column.localPosition = new Vector3(-0.37f, 0.91f, 1.6f);
            column.localRotation = Quaternion.Euler(22f, 0f, 0f);
            Part(PrimitiveType.Cylinder, column, new Vector3(0f, 0f, 0.16f), new Vector3(0.06f, 0.12f, 0.06f), Dash, false).localRotation = Quaternion.Euler(90f, 0f, 0f);
            wheelSpin = new GameObject("wheel").transform;
            wheelSpin.SetParent(column, false);
            const float R = 0.185f;
            MeshPart("steering rim", wheelSpin, VisualLook.SteeringRing, Vector3.zero, Vector3.one, WheelRim);
            foreach (float a in new[] { 90f, -90f, 180f })   // three spokes: left, right, down
            {
                var t = Part(PrimitiveType.Cube, wheelSpin, Quaternion.Euler(0f, 0f, a) * new Vector3(0f, R * 0.5f, 0f), new Vector3(0.05f, R, 0.018f), WheelRim, false);
                t.localRotation = Quaternion.Euler(0f, 0f, a);
            }
            Part(PrimitiveType.Cylinder, wheelSpin, Vector3.zero, new Vector3(0.09f, 0.025f, 0.09f), WheelRim, false).localRotation = Quaternion.Euler(90f, 0f, 0f);
            MeshPart("wheel centre", wheelSpin, VisualLook.ChamferedBox, new Vector3(0, 0, -0.024f), new Vector3(0.075f, 0.055f, 0.012f), Satin);

            // Pillars, roof lining, door tops, B-pillars.
            for (int s = -1; s <= 1; s += 2)
            {
                Beam("A-pillar", new Vector3(s * 0.78f, 0.95f, 2.3f), new Vector3(s * 0.69f, 1.4f, 1.86f), 0.075f, Pillar);
                Box("door", new Vector3(s * 0.86f, 0.68f, 1.0f), new Vector3(0.07f, 0.5f, 1.75f), Door);
                Box("sill", new Vector3(s * 0.83f, 0.94f, 1.0f), new Vector3(0.11f, 0.03f, 1.75f), Pillar);
                Box("B-pillar", new Vector3(s * 0.8f, 1.17f, 0.28f), new Vector3(0.07f, 0.48f, 0.1f), Pillar);
                // Door mirrors outside, in body colour with a glass face.
                Box("mirror", new Vector3(s * 0.99f, 1.0f, 1.98f), new Vector3(0.17f, 0.11f, 0.07f), paint);
                Box("mirror glass", new Vector3(s * 0.99f, 1.0f, 1.946f), new Vector3(0.15f, 0.09f, 0.005f), MirrorGlass);
            }
            Box("roof lining", new Vector3(0f, 1.405f, 0.85f), new Vector3(1.48f, 0.02f, 2.05f), Lining);
            Box("header", new Vector3(0f, 1.385f, 1.86f), new Vector3(1.4f, 0.06f, 0.09f), Lining);
            Beam("mirror stem", new Vector3(0f, 1.39f, 1.84f), new Vector3(0f, 1.3f, 1.8f), 0.015f, Pillar);
            Box("rear-view mirror", new Vector3(0f, 1.28f, 1.79f), new Vector3(0.25f, 0.07f, 0.03f), Pillar);

            // Bonnet and the tops of the wings, in the car's paint: the part of the car a driver actually sees.
            Box("bonnet", new Vector3(0f, 0.89f, 2.93f), new Vector3(1.6f, 0.05f, 1.28f), paint, Quaternion.Euler(3f, 0f, 0f));
            for (int s = -1; s <= 1; s += 2) Box("wing", new Vector3(s * 0.83f, 0.9f, 2.93f), new Vector3(0.1f, 0.07f, 1.28f), paint, Quaternion.Euler(3f, 0f, 0f));
        }

        void Box(string name, Vector3 pos, Vector3 size, Color c) { Box(name, pos, size, c, Quaternion.identity); }
        void Box(string name, Vector3 pos, Vector3 size, Color c, Quaternion rot)
        {
            var t = Part(PrimitiveType.Cube, root, pos, size, c, false);
            t.name = name; t.localRotation = rot;
        }

        void Beam(string name, Vector3 a, Vector3 b, float thick, Color c)
        {
            var t = Part(PrimitiveType.Cube, root, (a + b) * 0.5f, new Vector3(thick, thick, Vector3.Distance(a, b)), c, false);
            t.name = name; t.localRotation = Quaternion.LookRotation(b - a, Vector3.up);
        }

        static void MeshPart(string name, Transform parent, Mesh mesh, Vector3 pos, Vector3 size, Color colour)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false);
            g.transform.localPosition = pos; g.transform.localScale = size;
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = Mat(colour, false);
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        }

        static readonly Dictionary<long, Material> mats = new Dictionary<long, Material>();

        static Transform Part(PrimitiveType type, Transform parent, Vector3 pos, Vector3 size, Color c, bool unlit)
        {
            var go = GameObject.CreatePrimitive(type);
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = Mat(c, unlit);
            // The cabin is lit by the day outside, not shadowed by its own roof into a black box.
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return go.transform;
        }

        static Material Mat(Color c, bool unlit)
        {
            long key = ((long)Mathf.RoundToInt(c.r * 255) << 24) | ((long)Mathf.RoundToInt(c.g * 255) << 16) | ((long)Mathf.RoundToInt(c.b * 255) << 8) | (unlit ? 1L : 0L);
            Material m;
            if (mats.TryGetValue(key, out m) && m != null) return m;
            bool srp = GraphicsSettings.currentRenderPipeline != null;
            Shader s = Shader.Find(unlit ? (srp ? "Universal Render Pipeline/Unlit" : "Unlit/Color") : (srp ? "Universal Render Pipeline/Lit" : "Standard"));
            m = new Material(s) { color = c };
            if (!unlit && m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.25f);
            mats[key] = m;
            return m;
        }
    }
}
