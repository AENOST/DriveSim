// A town bus for the streets (Kirill, 2026-12-11: "mer trafik, mer liv i staden"). Built from primitives in the
// town's style: a long body in Skånetrafiken-ish green and yellow, a band of windows, doors on the kerb side, a
// destination sign and big wheels. Its origin sits where a car's does - on the road under the rear axle of a car,
// with the front 3.6 m ahead - so the simulation's reference point and gaps work for it unchanged.
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class BusBody : MonoBehaviour
    {
        public static GameObject Build(string id, float length, Transform parent)
        {
            var root = new GameObject("npc:" + id);
            root.transform.SetParent(parent, false);
            float w = 2.5f, front = 3.6f, rear = front - length, cz = (front + rear) / 2f;
            // ---- LOOK: the Visual lane (Gemini) may change anything between here and END LOOK. Rules: docs/agents/figures.md
            Color body = new Color(0.36f, 0.62f, 0.28f), band = new Color(0.96f, 0.80f, 0.18f), glass = new Color(0.16f, 0.2f, 0.24f);
            // ---- END LOOK
            Box(root.transform, new Vector3(0, 1.75f, cz), new Vector3(w, 2.6f, length), body);
            Box(root.transform, new Vector3(0, 0.55f, cz), new Vector3(w + 0.02f, 0.35f, length - 0.1f), band);
            Box(root.transform, new Vector3(0, 2.15f, cz - 0.2f), new Vector3(w + 0.03f, 0.95f, length - 1.6f), glass);   // side windows
            Box(root.transform, new Vector3(0, 1.85f, front + 0.01f), new Vector3(w - 0.2f, 1.5f, 0.04f), glass);          // windscreen
            Box(root.transform, new Vector3(0, 2.85f, front + 0.02f), new Vector3(1.6f, 0.3f, 0.04f), new Color(0.95f, 0.65f, 0.1f));   // destination sign
            for (int k = 0; k < 2; k++)   // doors on the right, the kerb side
                Box(root.transform, new Vector3(w / 2f + 0.02f, 1.35f, front - 1.4f - k * (length * 0.45f)), new Vector3(0.04f, 2.2f, 1.2f), glass);
            foreach (float z in new[] { front - 2.2f, rear + 2.5f })
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    var wh = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    Object.Destroy(wh.GetComponent<Collider>());
                    wh.transform.SetParent(root.transform, false);
                    wh.transform.localPosition = new Vector3(sd * (w / 2f - 0.15f), 0.5f, z);
                    wh.transform.localRotation = Quaternion.Euler(0, 0, 90);
                    wh.transform.localScale = new Vector3(1.0f, 0.18f, 1.0f);
                    Paint(wh, new Color(0.08f, 0.08f, 0.09f));
                }
            return root;
        }

        static void Box(Transform parent, Vector3 pos, Vector3 size, Color c)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos; g.transform.localScale = size;
            Paint(g, c);
        }

        static readonly System.Collections.Generic.Dictionary<Color, Material> mats = new System.Collections.Generic.Dictionary<Color, Material>();
        static void Paint(GameObject g, Color c)
        {
            Material m;
            if (!mats.TryGetValue(c, out m) || m == null)
            {
                bool srp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
                Shader sh = Shader.Find(srp ? "Universal Render Pipeline/Lit" : "Standard");
                if (sh == null) return;
                m = new Material(sh) { color = c }; mats[c] = m;
            }
            g.GetComponent<Renderer>().sharedMaterial = m;
        }
    }
}
