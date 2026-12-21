// Vans (skåpbilar) and lorries (lastbilar) for the town's traffic (Kirill, 2026-12-21: "make the traffic a lot more
// populated and more realistic"). Built from primitives like BusBody, unbranded. Same origin convention as a car
// and the bus: on the road, with the front 3.6 m ahead, so the simulation's reference point and gaps work unchanged.
// They blink before a turn, as the cars do: the runner sets Signal from NpcState.Turn.
//
// NOT YET SEEN IN THE EDITOR: written and checked against the SimCore tests only. Open TrackSandbox, rebuild the
// scene (DriveSim -> Build sandbox scene) and look before trusting the proportions.
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class LorryBody : MonoBehaviour
    {
        [System.NonSerialized] public Indicator Signal;
        Renderer[] left = new Renderer[0], right = new Renderer[0];
        Indicator shown = (Indicator)(-1); bool flashOn;

        public static LorryBody Build(string id, string kind, float length, Transform parent)
        {
            var root = new GameObject("npc:" + id);
            root.transform.SetParent(parent, false);
            var me = root.AddComponent<LorryBody>();
            bool lorry = kind == "lorry";
            float w = lorry ? 2.5f : 2.0f, front = 3.6f, rear = front - length;
            int h = 29; unchecked { foreach (char c in id ?? "") h = h * 41 + c; }
            h &= 0x7fffffff;
            // ---- LOOK: the Visual lane may change anything between here and END LOOK. Rules: docs/agents/figures.md
            Color[] vanPaint = { new Color(0.92f, 0.93f, 0.93f), new Color(0.92f, 0.93f, 0.93f), new Color(0.62f, 0.65f, 0.68f), new Color(0.16f, 0.25f, 0.42f), new Color(0.80f, 0.20f, 0.15f) };
            Color[] cabPaint = { new Color(0.92f, 0.93f, 0.93f), new Color(0.15f, 0.30f, 0.55f), new Color(0.70f, 0.12f, 0.12f), new Color(0.18f, 0.20f, 0.22f), new Color(0.95f, 0.75f, 0.15f) };
            Color boxPaint = new Color(0.88f, 0.89f, 0.88f), glass = VisualLook.Glass, trim = VisualLook.Graphite;
            // ---- END LOOK
            if (lorry)
            {
                Color cab = cabPaint[h % cabPaint.Length];
                const float cabLen = 2.3f, cabH = 2.9f, boxH = 3.5f;
                float cabZ = front - cabLen / 2f, boxFront = front - cabLen - 0.25f, boxZ = (boxFront + rear) / 2f;
                Box(root.transform, new Vector3(0, 0.55f + cabH / 2f, cabZ), new Vector3(w, cabH, cabLen), cab, true);
                Box(root.transform, new Vector3(0, 0.55f + cabH * 0.66f, front + 0.012f), new Vector3(w - 0.25f, cabH * 0.38f, 0.035f), glass, true);
                for (int sd = -1; sd <= 1; sd += 2)
                    Box(root.transform, new Vector3(sd * (w / 2f + 0.012f), 0.55f + cabH * 0.66f, cabZ + 0.35f), new Vector3(0.028f, cabH * 0.36f, 1.0f), glass);
                Box(root.transform, new Vector3(0, 0.9f + boxH / 2f, boxZ), new Vector3(w, boxH, boxFront - rear), boxPaint, true);
                Box(root.transform, new Vector3(0, 0.62f, (front + rear) / 2f), new Vector3(w - 0.6f, 0.35f, length - 0.3f), trim);   // chassis
                Box(root.transform, new Vector3(0, 0.62f, front + 0.02f), new Vector3(w - 0.1f, 0.35f, 0.06f), trim);                   // bumper
                Wheels(root.transform, w, new[] { front - 1.4f, rear + 1.6f }, 0.52f, trim);
            }
            else
            {
                Color paint = vanPaint[h % vanPaint.Length];
                const float bodyH = 1.95f;
                Box(root.transform, new Vector3(0, 0.35f + bodyH / 2f, (front + rear) / 2f), new Vector3(w, bodyH, length), paint, true);
                Box(root.transform, new Vector3(0, 0.35f + bodyH * 0.72f, front - 0.25f), new Vector3(w - 0.2f, bodyH * 0.36f, 0.5f), glass, true);   // sloped windscreen, roughly
                for (int sd = -1; sd <= 1; sd += 2)
                    Box(root.transform, new Vector3(sd * (w / 2f + 0.012f), 0.35f + bodyH * 0.70f, front - 1.1f), new Vector3(0.028f, bodyH * 0.32f, 0.9f), glass);
                Box(root.transform, new Vector3(0, 0.45f, front + 0.02f), new Vector3(w - 0.05f, 0.25f, 0.06f), trim);
                Box(root.transform, new Vector3(0, 0.45f, rear - 0.02f), new Vector3(w - 0.05f, 0.25f, 0.06f), trim);
                Wheels(root.transform, w, new[] { front - 0.9f, rear + 1.0f }, 0.34f, trim);
            }
            // Lights: white at the front, dim red at the back, and amber blinkers at all four corners.
            float top = lorry ? 0.85f : 0.75f;
            var l = new System.Collections.Generic.List<Renderer>(); var r = new System.Collections.Generic.List<Renderer>();
            for (int sd = -1; sd <= 1; sd += 2)
            {
                Box(root.transform, new Vector3(sd * (w / 2f - 0.30f), top, front + 0.04f), new Vector3(0.32f, 0.14f, 0.02f), new Color(0.94f, 0.97f, 1f));
                Box(root.transform, new Vector3(sd * (w / 2f - 0.25f), top, rear - 0.04f), new Vector3(0.20f, 0.18f, 0.02f), new Color(0.64f, 0.05f, 0.07f));
                foreach (float z in new[] { front + 0.045f, rear - 0.045f })
                {
                    var lamp = Box(root.transform, new Vector3(sd * (w / 2f - 0.06f), top, z), new Vector3(0.10f, 0.10f, 0.02f), AmberOff);
                    (sd < 0 ? l : r).Add(lamp.GetComponent<Renderer>());   // x < 0 is the left side: the body faces +z
                }
            }
            me.left = l.ToArray(); me.right = r.ToArray();
            return me;
        }

        static readonly Color Amber = new Color(1.0f, 0.62f, 0.05f), AmberOff = new Color(0.45f, 0.32f, 0.12f);

        void Update()
        {
            bool flash = Mathf.Repeat(Time.time * 1.5f, 1f) < 0.5f;   // the same rate as CarBody and the on-screen blinker
            if (Signal == shown && flash == flashOn) return;
            shown = Signal; flashOn = flash;
            foreach (var x in left) Set(x, Signal == Indicator.Left && flash);
            foreach (var x in right) Set(x, Signal == Indicator.Right && flash);
        }

        static void Set(Renderer x, bool on) { if (x != null) x.sharedMaterial = Mat(on ? Amber : AmberOff); }

        static void Wheels(Transform root, float w, float[] zs, float radius, Color tyre)
        {
            foreach (float z in zs)
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    var wh = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    Object.Destroy(wh.GetComponent<Collider>());
                    wh.transform.SetParent(root, false);
                    wh.transform.localPosition = new Vector3(sd * (w / 2f - 0.15f), radius, z);
                    wh.transform.localRotation = Quaternion.Euler(0, 0, 90);
                    wh.transform.localScale = new Vector3(radius * 2f, 0.16f, radius * 2f);
                    wh.GetComponent<Renderer>().sharedMaterial = Mat(tyre);
                }
        }

        static GameObject Box(Transform parent, Vector3 pos, Vector3 size, Color c, bool chamfer = false)
        {
            GameObject g;
            if (chamfer)
            {
                g = new GameObject("bevelled part");
                g.AddComponent<MeshFilter>().sharedMesh = VisualLook.ChamferedBox;
                g.AddComponent<MeshRenderer>();
            }
            else
            {
                g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.Destroy(g.GetComponent<Collider>());
            }
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos; g.transform.localScale = size;
            var m = Mat(c);
            if (m != null) g.GetComponent<Renderer>().sharedMaterial = m;
            return g;
        }

        static readonly System.Collections.Generic.Dictionary<Color, Material> mats = new System.Collections.Generic.Dictionary<Color, Material>();
        static Material Mat(Color c)
        {
            Material m;
            if (mats.TryGetValue(c, out m) && m != null) return m;
            bool srp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
            Shader sh = Shader.Find(srp ? "Universal Render Pipeline/Lit" : "Standard");
            if (sh == null) return null;
            m = new Material(sh) { color = c, hideFlags = HideFlags.DontSave };
            VisualLook.Matte(m, c == VisualLook.Glass ? 0.55f : 0.28f);
            mats[c] = m;
            return m;
        }
    }
}
