// A person on the street who looks alive (Kirill, 2026-12-10: "kan du göra människorna lite levande"). Built
// from primitives in the town's style, with hips, shoulders and a neck that move: legs and arms swing in step with
// the distance actually walked (so feet do not skate), the body bobs and sways a little, and someone waiting at the
// kerb shifts their weight, breathes and looks left and right for traffic before crossing - the habit the app
// teaches. Height, build, skin, clothes, hair and an occasional bag are picked from the id, so the same person
// looks the same every run. Cosmetic only: the simulation knows a point, a heading and whether they are walking.
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class PedestrianFigure : MonoBehaviour
    {
        Transform hipL, hipR, kneeL, kneeR, shoulderL, shoulderR, elbowL, elbowR, torso, neck;
        float stride, phase, swing, look, lookTarget, nextLook, seed, scale;
        Vector3 lastPos; bool primed;

        // ---- LOOK: the Visual lane (Gemini) may change anything between here and END LOOK. Rules: docs/agents/figures.md
        static readonly Color[] Skins = { new Color(0.96f, 0.80f, 0.69f), new Color(0.87f, 0.69f, 0.56f), new Color(0.72f, 0.53f, 0.40f), new Color(0.55f, 0.38f, 0.26f), new Color(0.36f, 0.25f, 0.18f) };
        static readonly Color[] Coats = { new Color(0.20f, 0.42f, 0.67f), new Color(0.71f, 0.29f, 0.25f), new Color(0.86f, 0.66f, 0.28f), new Color(0.29f, 0.51f, 0.37f), new Color(0.48f, 0.55f, 0.62f), new Color(0.58f, 0.36f, 0.55f), new Color(0.93f, 0.91f, 0.85f), new Color(0.18f, 0.24f, 0.32f) };
        static readonly Color[] Trousers = { new Color(0.18f, 0.18f, 0.22f), new Color(0.20f, 0.26f, 0.42f), new Color(0.35f, 0.30f, 0.25f), new Color(0.10f, 0.10f, 0.10f) };
        static readonly Color[] Hair = { new Color(0.10f, 0.08f, 0.06f), new Color(0.35f, 0.22f, 0.12f), new Color(0.75f, 0.60f, 0.35f), new Color(0.55f, 0.55f, 0.55f), new Color(0.55f, 0.20f, 0.10f) };
        // ---- END LOOK

        public static PedestrianFigure Build(string id, Transform parent)
        {
            uint h = 2166136261; unchecked { foreach (char ch in id) h = (h ^ ch) * 16777619; }
            System.Func<int, int> pick = n => { unchecked { h = h * 1103515245 + 12345; } return (int)((h >> 8) % (uint)n); };

            var root = new GameObject("pedestrian:" + id);
            root.transform.SetParent(parent, false);
            var f = root.AddComponent<PedestrianFigure>();
            bool child = pick(6) == 0;
            f.scale = child ? 0.68f + pick(10) * 0.01f : 0.92f + pick(16) * 0.01f;
            float wide = child ? 0.9f : 0.9f + pick(4) * 0.06f;
            f.seed = pick(1000) * 0.0137f;
            f.stride = 0.72f * f.scale;
            f.nextLook = pick(20) * 0.1f;

            Color skin = Skins[pick(Skins.Length)], coat = Coats[pick(Coats.Length)], legs = Trousers[pick(Trousers.Length)], hair = Hair[pick(Hair.Length)];
            Color shoes = VisualLook.Graphite;

            var body = new GameObject("body").transform;
            body.SetParent(root.transform, false);
            body.localScale = new Vector3(f.scale * wide, f.scale, f.scale * wide);

            // Legs: hip pivots at 0.9 m, thigh, then a knee pivot for the shin and a shoe.
            f.hipL = Joint(body, "hipL", new Vector3(-0.09f, 0.9f, 0));
            f.hipR = Joint(body, "hipR", new Vector3(0.09f, 0.9f, 0));
            foreach (var hip in new[] { f.hipL, f.hipR })
            {
                Part(hip, PrimitiveType.Cube, new Vector3(0, -0.22f, 0), new Vector3(0.14f, 0.46f, 0.16f), legs);
                var knee = Joint(hip, "knee", new Vector3(0, -0.45f, 0));
                Part(knee, PrimitiveType.Cube, new Vector3(0, -0.2f, 0), new Vector3(0.12f, 0.42f, 0.14f), legs);
                Part(knee, PrimitiveType.Cube, new Vector3(0, -0.42f, 0.05f), new Vector3(0.12f, 0.07f, 0.26f), shoes);
                if (hip == f.hipL) f.kneeL = knee; else f.kneeR = knee;
            }

            // Torso pivots at the hips, so the sway and the breathing move the shoulders, arms and head with it.
            f.torso = Joint(body, "torso", new Vector3(0, 0.9f, 0));
            Part(f.torso, PrimitiveType.Cube, new Vector3(0, 0.33f, 0), new Vector3(0.42f, 0.62f, 0.24f), coat);
            // Slim jacket opening and a collar, part of the torso (not separate animated joints).
            Part(f.torso, PrimitiveType.Cube, new Vector3(0, 0.31f, 0.124f), new Vector3(0.025f, 0.44f, 0.012f), legs);
            Part(f.torso, PrimitiveType.Cube, new Vector3(0, 0.60f, 0.012f), new Vector3(0.27f, 0.085f, 0.22f), coat);
            if (pick(3) == 0) Part(f.torso, PrimitiveType.Cube, new Vector3(0, 0.32f, -0.17f), new Vector3(0.3f, 0.36f, 0.12f), Coats[pick(Coats.Length)]);   // backpack
            f.neck = Joint(f.torso, "neck", new Vector3(0, 0.66f, 0));
            Part(f.neck, PrimitiveType.Sphere, new Vector3(0, 0.14f, 0), new Vector3(0.22f, 0.25f, 0.22f), skin);
            Part(f.neck, PrimitiveType.Sphere, new Vector3(0, 0.2f, -0.015f), new Vector3(0.235f, 0.16f, 0.235f), hair);
            if (pick(4) == 0) Part(f.neck, PrimitiveType.Cylinder, new Vector3(0, 0.28f, 0), new Vector3(0.25f, 0.035f, 0.25f), Coats[pick(Coats.Length)]);   // a hat

            f.shoulderL = Joint(f.torso, "shoulderL", new Vector3(-0.27f, 0.6f, 0));
            f.shoulderR = Joint(f.torso, "shoulderR", new Vector3(0.27f, 0.6f, 0));
            foreach (var sh in new[] { f.shoulderL, f.shoulderR })
            {
                Part(sh, PrimitiveType.Cube, new Vector3(0, -0.15f, 0), new Vector3(0.11f, 0.32f, 0.13f), coat);
                var elbow = Joint(sh, "elbow", new Vector3(0, -0.3f, 0));
                Part(elbow, PrimitiveType.Cube, new Vector3(0, -0.13f, 0), new Vector3(0.1f, 0.26f, 0.11f), coat);
                Part(elbow, PrimitiveType.Sphere, new Vector3(0, -0.29f, 0), new Vector3(0.08f, 0.09f, 0.08f), skin);
                if (sh == f.shoulderL) f.elbowL = elbow; else f.elbowR = elbow;
            }
            if (!child && pick(4) == 0) Part(f.elbowR, PrimitiveType.Cube, new Vector3(0, -0.42f, 0), new Vector3(0.08f, 0.26f, 0.32f), Coats[pick(Coats.Length)]);   // a bag in the hand
            return f;
        }

        /// <summary>Place and animate. walking: on the move (the sim's Active). dt: this frame's time.</summary>
        public void Pose(Vector3 pos, Quaternion facing, bool walking, float dt)
        {
            if (!primed) { lastPos = pos; primed = true; }
            float moved = new Vector2(pos.x - lastPos.x, pos.z - lastPos.z).magnitude;
            lastPos = pos;
            if (moved > 1f) moved = 0f;   // a respawn, not a step

            // Legs follow the ground covered: one full cycle every two strides.
            phase += moved / stride * Mathf.PI;
            swing = Mathf.MoveTowards(swing, walking && moved > 1e-4f ? 1f : 0f, dt * 4f);
            float s = Mathf.Sin(phase), c = Mathf.Cos(phase);
            float t = Time.time + seed * 10f;

            float legDeg = 28f * swing, armDeg = 24f * swing;
            hipL.localRotation = Quaternion.Euler(s * legDeg, 0, 0);
            hipR.localRotation = Quaternion.Euler(-s * legDeg, 0, 0);
            // Knees bend on the leg swinging forward, never backwards.
            kneeL.localRotation = Quaternion.Euler(-Mathf.Max(0f, -c) * 35f * swing, 0, 0);
            kneeR.localRotation = Quaternion.Euler(-Mathf.Max(0f, c) * 35f * swing, 0, 0);
            // Standing: arms hang slightly out; walking: opposite arm to opposite leg, elbows a little bent.
            float hang = 4f + Mathf.Sin(t * 0.7f) * 1.5f * (1f - swing);
            shoulderL.localRotation = Quaternion.Euler(-s * armDeg, 0, -hang);
            shoulderR.localRotation = Quaternion.Euler(s * armDeg, 0, hang);
            elbowL.localRotation = Quaternion.Euler(-12f * swing - 6f, 0, 0);
            elbowR.localRotation = Quaternion.Euler(-12f * swing - 6f, 0, 0);

            // Waiting: shift weight now and then, breathe, and look both ways. Walking: a slight sway with the step.
            float weight = Mathf.Sin(t * 0.45f) * 3f * (1f - swing);
            float breathe = 1f + Mathf.Sin(t * 1.6f) * 0.012f * (1f - swing);
            torso.localRotation = Quaternion.Euler(3f * swing, s * 4f * swing, weight + s * 2f * swing);
            torso.localScale = new Vector3(1f, breathe, 1f);
            if (!walking && Time.time >= nextLook)
            {
                lookTarget = lookTarget > 0f ? -55f : 55f;
                nextLook = Time.time + 1.2f + Mathf.Repeat(seed * 7.3f + Time.time, 1.8f);
            }
            if (walking) { lookTarget = 0f; nextLook = Time.time + 0.5f; }
            look = Mathf.MoveTowards(look, lookTarget, dt * 140f);
            neck.localRotation = Quaternion.Euler(0, look, 0);

            float bob = Mathf.Abs(s) * 0.045f * swing * scale;
            transform.SetPositionAndRotation(pos + Vector3.up * bob, facing);
        }

        static Transform Joint(Transform parent, string name, Vector3 at)
        {
            var j = new GameObject(name).transform;
            j.SetParent(parent, false);
            j.localPosition = at;
            return j;
        }

        static readonly System.Collections.Generic.Dictionary<Color, Material> mats = new System.Collections.Generic.Dictionary<Color, Material>();

        static void Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 size, Color col)
        {
            GameObject go;
            if (type == PrimitiveType.Cube || type == PrimitiveType.Sphere)
            {
                go = new GameObject(type == PrimitiveType.Cube ? "tailored clothing" : "faceted person part");
                go.AddComponent<MeshFilter>().sharedMesh = type == PrimitiveType.Cube ? VisualLook.ChamferedBox : VisualLook.FacetedSphere;
                go.AddComponent<MeshRenderer>();
            }
            else
            {
                go = GameObject.CreatePrimitive(type);
                Destroy(go.GetComponent<Collider>());
            }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            Material m;
            if (!mats.TryGetValue(col, out m) || m == null)
            {
                bool srp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
                Shader sh = Shader.Find(srp ? "Universal Render Pipeline/Lit" : "Standard");
                if (sh == null) return;
                m = new Material(sh) { color = col, hideFlags = HideFlags.DontSave };
                VisualLook.Matte(m, 0.12f);
                mats[col] = m;
            }
            r.sharedMaterial = m;
        }
    }
}
